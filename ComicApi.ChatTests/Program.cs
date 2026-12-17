using ComicApi.DTOs.Chat;
using ComicApi.Models;
using ComicApi.Repositories;
using ComicApi.Services;
using ComicApi.Services.Chat;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

var repo = new FakeRepository();
var llm = new FakeLlm();
using var catalog = new CatalogCache(Options.Create(new CatalogCacheOptions()));
using var replies = new ChatReplyCache();
var chat = new ChatService(repo, llm, catalog, replies, NullLogger<ChatService>.Instance);

var hot = await chat.AskAsync("Truyện nào đang hot?");
Check(hot.Intent == "Hot" && hot.Comics.Single().Id == 1 && llm.Calls == 0, "Danh sách hot");
var latest = await chat.AskAsync("Truyện mới cập nhật");
Check(latest.Intent == "Latest" && llm.Calls == 0, "Danh sách mới");
var suggestion = await chat.AskAsync("Gợi ý truyện hành động");
Check(suggestion.Comics.Single().Id == 1 && llm.Calls == 0, "Gợi ý thể loại trực tiếp");
var summary = await chat.AskAsync("Tóm tắt Truyện Mẫu");
Check(summary.Reply == "Tóm tắt mẫu" && summary.Comics.Single().Id == 1, "Tóm tắt");
await chat.AskAsync("Tóm tắt Truyện Mẫu");
Check(llm.Calls == 1 && repo.Calls == 1, "Sử dụng cache");
catalog.Invalidate();
await chat.AskAsync("Truyện nào đang hot?");
Check(repo.Calls == 2, "Xóa cache danh mục");
await chat.AskAsync("Tóm tắt bình luận Truyện Mẫu");
await chat.AskAsync("Tóm tắt bình luận Truyện Mẫu");
Check(llm.Calls == 3, "Bình luận không dùng cache câu trả lời");
llm.Fail = true;
var fallback = await chat.AskAsync("Tóm tắt nội dung Truyện Mẫu");
Check(fallback.Comics.Count == 1, "Dự phòng khi AI lỗi");

using var slowHttp = new HttpClient(new SlowHandler()) { BaseAddress = new Uri("https://example.invalid/") };
var client = new OpenRouterClient(slowHttp,
    Options.Create(new OpenRouterSettings { ApiKey = "test", ResponseTimeoutMs = 1000 }),
    NullLogger<OpenRouterClient>.Instance);
try
{
    await client.GenerateAsync("test", "test");
    throw new Exception("Thiếu lỗi hết thời gian chờ");
}
catch (LlmException ex) when (ex.StatusCode == 504) { }
Console.WriteLine("Các kiểm tra chatbot đã đạt.");

sealed class SlowHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), ct);
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
    }
}

sealed class FakeRepository : IChatRepository
{
    public int Calls { get; private set; }
    public Task<List<ChatComicInfo>> GetCatalogAsync()
    {
        Calls++;
        return Task.FromResult(new List<ChatComicInfo>
        {
            new() { Id = 1, Title = "Truyện Mẫu", Description = "Mô tả", ViewCount = 100,
                UpdatedAt = new DateTime(2026, 1, 1), Genres = new() { "Hành động" } }
        });
    }
    public Task<int> CountCommentsAsync(int comicId) => Task.FromResult(1);
    public Task<List<string>> GetRecentCommentsAsync(int comicId, int take) => Task.FromResult(new List<string> { "Hay" });
    public Task<IEnumerable<Comic>> GetAllAsync() => throw new NotSupportedException();
    public Task<Comic?> GetByIdAsync(int id) => throw new NotSupportedException();
    public Task AddAsync(Comic entity) => throw new NotSupportedException();
    public void Update(Comic entity) => throw new NotSupportedException();
    public void Delete(Comic entity) => throw new NotSupportedException();
    public Task SaveAsync() => throw new NotSupportedException();
}

sealed class FakeLlm : ILlmClient
{
    public int Calls { get; private set; }
    public bool Fail { get; set; }
    public Task<string> GenerateAsync(string systemPrompt, string userMessage, bool json = false, CancellationToken ct = default)
    {
        Calls++;
        if (Fail) throw new LlmException(502, "AI lỗi");
        return Task.FromResult("{\"reply\":\"Tóm tắt mẫu\",\"comicIds\":[1]}");
    }
    public Task<List<string>> ListModelsAsync(CancellationToken ct = default) => Task.FromResult(new List<string>());
}
