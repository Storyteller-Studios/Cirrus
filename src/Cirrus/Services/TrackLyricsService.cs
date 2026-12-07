using Cirrus.Base.Services.Abstract;
using Cirrus.Extensions;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Models.Business.Playback;

namespace Cirrus.Services;

internal static class TrackLyricsService
{
    public static async Task<TrackLyrics> GetLyricsAsync(IAudioTrack<ulong> track, bool saveToCache = true)
    {
        var cache = ICacheService.GetService();
        if (cache is not null && await cache.GetLyricsAsync(track.TrackId) is { } cachedLyrics)
        {
            return cachedLyrics;
        }

        var response = await Network.Client.Track.GetLyricsAsync(track.TrackId);
        var lyrics = response.ToLocal(track.Duration);
        if (saveToCache && cache is not null)
        {
            await cache.SaveLyricsAsync(track.TrackId, lyrics);
        }

        return lyrics;
    }
}
