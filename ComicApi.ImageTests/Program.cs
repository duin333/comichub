using ComicApi.Services;
using ImageMagick;
using ImageOptimizer = ComicApi.Services.ImageOptimizer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;

var passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
    Console.WriteLine($"ĐẠT: {message}");
}

byte[] Fixture(uint width, uint height, MagickFormat format)
{
    using var image = new MagickImage(MagickColors.CornflowerBlue, width, height);
    return image.ToByteArray(format);
}

async Task Reject(byte[] bytes, string message)
{
    try { await ImageOptimizer.OptimizeAsync(new MemoryStream(bytes), ImageOptimizer.Page); }
    catch (InvalidUploadException) { Check(true, message); return; }
    throw new Exception(message);
}

// Mỗi định dạng vẫn upload được, kết quả đọc lại được bằng bộ giải mã thật.
foreach (var format in new[] { MagickFormat.Jpeg, MagickFormat.Png, MagickFormat.Gif, MagickFormat.WebP })
{
    var result = (await ImageOptimizer.OptimizeAsync(new MemoryStream(Fixture(1600, 2400, format)),
        ImageOptimizer.Cover, ImageOptimizer.Thumb)).ToArray();
    Check(result[0].Width == 800 && result[0].Height == 1200 && result[0].Extension == ".webp",
        $"{format}: bìa đúng 800x1200 WebP");
    using var thumb = new MagickImage(result[1].Data);
    Check(thumb.Width == 320 && thumb.Height == 480 && thumb.Format == MagickFormat.WebP,
        $"{format}: thumbnail đúng 320x480 WebP");
}

var small = (await ImageOptimizer.OptimizeAsync(new MemoryStream(Fixture(100, 80, MagickFormat.Png)),
    ImageOptimizer.Cover))[0];
Check(small.Width == 100 && small.Height == 80, "Không phóng to ảnh nhỏ");
var page = (await ImageOptimizer.OptimizeAsync(new MemoryStream(Fixture(2400, 800, MagickFormat.Png)),
    ImageOptimizer.Page))[0];
Check(page.Width == 1200 && page.Height == 400, "Trang truyện thu nhỏ giữ tỉ lệ");
var longPage = (await ImageOptimizer.OptimizeAsync(new MemoryStream(Fixture(10, 17000, MagickFormat.Png)),
    ImageOptimizer.Page))[0];
using (var decoded = new MagickImage(longPage.Data))
    Check(longPage.Extension == ".jpg" && decoded.Format == MagickFormat.Jpeg && decoded.Height == 17000,
        "Webtoon quá dài lưu JPEG đọc được");

using (var original = new MagickImage(MagickColors.Red, 40, 80))
{
    var exif = new ExifProfile();
    exif.SetValue(ExifTag.Orientation, (ushort)6);
    exif.SetValue(ExifTag.Artist, "Thông tin riêng tư");
    original.SetProfile(exif);
    original.Orientation = Orientation.RightTop;
    var output = (await ImageOptimizer.OptimizeAsync(new MemoryStream(original.ToByteArray(MagickFormat.Jpeg)),
        ImageOptimizer.Cover))[0];
    using var decoded = new MagickImage(output.Data);
    Check(decoded.Width == 80 && decoded.Height == 40, "Xoay đúng hướng EXIF");
    Check(decoded.ProfileNames.Count() == 0, "Không giữ EXIF hoặc metadata trong ảnh xuất");
}

using (var animation = new MagickImageCollection())
{
    animation.Add(new MagickImage(MagickColors.Red, 30, 30));
    animation.Add(new MagickImage(MagickColors.Blue, 30, 30));
    foreach (var format in new[] { MagickFormat.Gif, MagickFormat.WebP })
    {
        var output = (await ImageOptimizer.OptimizeAsync(new MemoryStream(animation.ToByteArray(format)),
            ImageOptimizer.Page))[0];
        using var frames = new MagickImageCollection(output.Data);
        using var pixels = frames[0].GetPixels();
        var color = pixels.GetPixel(15, 15).ToColor()!;
        Check(frames.Count == 1 && color.R > color.B, $"{format}: chỉ lấy khung hình đầu");
    }
}

await Reject(new byte[32], "Từ chối file giả ảnh");
var png = Fixture(10, 10, MagickFormat.Png);
await Reject(png[..^12], "Từ chối PNG cắt dở");
await Reject(Fixture(30001, 1, MagickFormat.Png), "Từ chối cạnh vượt 30000px");
await Reject(Fixture(8000, 5001, MagickFormat.Png), "Từ chối ảnh vượt 40 triệu điểm ảnh");

var root = Path.Combine(Path.GetTempPath(), "comichub-image-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var storage = new FileStorage(new TestEnvironment(root));
    using var upload = new MemoryStream(Fixture(1600, 2400, MagickFormat.Png));
    var url = await storage.SaveImageAsync(new FormFile(upload, 0, upload.Length, "files", "cover.png"), "covers", 5_000_000);
    var mainPath = Path.Combine(root, url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
    var thumbPath = Path.Combine(Path.GetDirectoryName(mainPath)!, "thumbs", Path.GetFileName(mainPath));
    Check(File.Exists(mainPath) && File.Exists(thumbPath), "Upload bìa lưu đủ ảnh chính và thumbnail");
    storage.DeleteLocal(url);
    Check(!File.Exists(mainPath) && !File.Exists(thumbPath), "Xóa bìa xóa cả thumbnail");

    var seedDir = Path.Combine(root, "uploads", "seed", "covers");
    Directory.CreateDirectory(seedDir);
    await File.WriteAllBytesAsync(Path.Combine(seedDir, "original.png"), png);
    var report = await storage.OptimizeFolderAsync("seed/covers", 1);
    Check(report.Converted == 1 && report.Failed == 0 && report.Sql.Contains("UPDATE comics")
        && File.Exists(Path.Combine(seedDir, "original.png")), "Nén ảnh cũ giữ bản gốc và sinh SQL cập nhật");
}
finally { Directory.Delete(root, recursive: true); }

Console.WriteLine($"Hoàn tất {passed} kiểm tra xử lý ảnh.");

sealed class TestEnvironment(string root) : IWebHostEnvironment
{
    public string WebRootPath { get; set; } = root;
    public string ContentRootPath { get; set; } = root;
    public string EnvironmentName { get; set; } = "Testing";
    public string ApplicationName { get; set; } = "ComicApi.ImageTests";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
