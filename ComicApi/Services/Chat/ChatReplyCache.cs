using Microsoft.Extensions.Caching.Memory;

namespace ComicApi.Services.Chat;

// Giới hạn số câu trả lời lưu trong bộ nhớ và thời gian sử dụng lại.
public sealed class ChatReplyCache : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 256 });

    public bool TryGet(string key, out string value)
    {
        if (_cache.TryGetValue(key, out string? cached) && cached is not null)
        {
            value = cached;
            return true;
        }

        value = string.Empty;
        return false;
    }

    public void Set(string key, string value) => _cache.Set(key, value,
        new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) });

    public void Dispose() => _cache.Dispose();
}
