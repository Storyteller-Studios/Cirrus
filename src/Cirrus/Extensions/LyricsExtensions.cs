using System.Text.RegularExpressions;
using Cirrus.Helpers;
using Cirrus.Models.Business.Lyrics;
using Cirrus.Models.Network.Response.Track;

namespace Cirrus.Extensions;

public static class LyricsExtensions
{
    public record B2BLyricLine(TimeSpan Start, TimeSpan Duration, List<LyricFragment> Fragments);
    
    public static TrackLyrics ToLocal(this LyricsApiResponse resp, TimeSpan trackDuration)
    {
        TrackLyrics local = new()
        {
            SyncedLyricsContributor = resp.SyncedLyricsContributor,
            TranslationContributor = resp.TranslationContributor
        };
        try
        {
            var parsedLrc = LrcHelper.ParseLyrics(resp.OriginalLyrics?.Content ?? string.Empty, trackDuration);
            if(parsedLrc.Count == 0) return local;
            var pieces = parsedLrc.SkipWhile(t=>string.IsNullOrWhiteSpace(t.FallbackText)).ToList();
            // Fill in translation
            if (resp.TranslatedLyrics?.Content is { Length: > 0 } trans)
            {
                var parsedTransLrc = LrcHelper.ParseLyrics(resp.TranslatedLyrics?.Content ?? string.Empty, trackDuration);
                if(parsedTransLrc.Count > 0)
                {
                    foreach (var parsedLine in parsedTransLrc)
                    {
                        var match = pieces.FirstOrDefault(p => p.Start == parsedLine.Start);
                        if (match is { } mergedPiece &&
                            mergedPiece.FallbackText != parsedLine.FallbackText)
                        {
                            mergedPiece.Translation = parsedLine.FallbackText;
                        }
                    }
                }
                
            }
            
            // Fill in beat-to-beat lyrics
            if (pieces.Count > 0 &&
                resp.B2BLyrics?.Content is { Length: > 0 } lyrics)
            {
                var b2BLines = YrcHelper.ParseLyrics(lyrics);
                if(b2BLines is not null && b2BLines.Count > 0)
                {
                    var lastMatch = -1;
                    foreach (var line in b2BLines)
                    {
                        var initial = pieces.FindIndex(
                            lastMatch + 1,
                            p => B2BMatchByTime(p, line)
                        );
                        if (initial == -1) continue;
                        var trailing = pieces.FindIndex(
                            initial,
                            p => !B2BMatchByTime(p, line)
                        );
                        if (trailing == -1) trailing = pieces.Count;
                        int iterator;
                        for (iterator = initial; iterator < trailing; iterator++)
                        {
                            if (B2BMatchByContent(pieces[iterator], line)) break;
                        }
                        if (iterator < trailing) lastMatch = iterator;
                    }
                }
            }

            local.Lines = pieces;
            return local;
        }
        catch
        {
            return local;
        }
    }

    private static bool B2BMatchByTime(LyricLine line, B2BLyricLine b2BLine)
    {
        var start = Math.Max(line.Start.TotalMilliseconds, b2BLine.Start.TotalMilliseconds);
        var end = Math.Min((line.Start + line.Duration).TotalMilliseconds,
            (b2BLine.Start + b2BLine.Duration).TotalMilliseconds);
        var range = end - start;
        return range / line.Duration.TotalMilliseconds >= 0.5 ||
               range / b2BLine.Duration.TotalMilliseconds >= 0.5;
    }

    private static bool B2BMatchByContent(LyricLine line, B2BLyricLine b2BLine)
    {
        var lineText = line.FallbackText;
        List<LyricFragment> corrected = [];
        var empty = 0;
        foreach (var f in b2BLine.Fragments)
        {
            if (f.Text.Trim() == string.Empty)
            {
                empty++;
                continue;
            }

            if (!ApproximatelyEquals(
                    lineText.Trim(), f.Text.Trim(), 3,
                    out var matchPosition, out var matchLength
                ))
                continue;
            if (matchPosition > 0)
            {
                if (corrected.LastOrDefault() is { } last)
                {
                    last.Text += lineText[..matchPosition];
                }
                else
                {
                    matchLength += matchPosition;
                    matchPosition = 0;
                }
            }
            corrected.Add(new()
            {
                Start = f.Start,
                Duration = f.Duration,
                Text = lineText.Substring(matchPosition, matchLength)
            });
            lineText = lineText.Substring(matchPosition + matchLength);
        }
        if (corrected.Count + empty < b2BLine.Fragments.Count * 0.75d)
            return false;
        if (lineText.Length > 0)
        {
            corrected.LastOrDefault()?.Text += lineText;
        }
        line.Start = TimeSpan.FromMilliseconds(Math.Min(
            line.Start.TotalMilliseconds,
            corrected.FirstOrDefault()?.Start.TotalMilliseconds ?? double.MaxValue
        ));
        line.Duration = corrected.LastOrDefault()?.Start + corrected.LastOrDefault()?.Duration  - corrected.FirstOrDefault()?.Start ?? line.Duration;
        line.B2BLyrics = corrected;
        return true;
    }

    private static bool ApproximatelyEquals(string main, string pattern, int tolerance, out int position, out int length)
    {
        position = length = 0;
        var error = 0;
        int mainPos = -1, tempMainPos = main.IndexOf(pattern[0]);
        if (tempMainPos == -1) return false;
        foreach (var t in pattern)
        {
            while (tempMainPos < main.Length &&
                   !main[tempMainPos].ToString().Equals(t.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                tempMainPos++;
                error++;
                if (error > tolerance) return false;
            }
            if (tempMainPos == main.Length) return false;
            if (mainPos == -1) mainPos = tempMainPos;
            tempMainPos++;
        }
        position = mainPos;
        length = tempMainPos - mainPos;
        return true;
    }

    public static bool MatchPosition(this IList<LyricLine> lines, TimeSpan pos, out float[] matches)
    {
        if (lines.Count == 0)
        {
            matches = [-0.5f];
            return false;
        }
        
        List<float> res = new();
        for (var i = 0; i < lines.Count; i++)
        {
            if (pos >= lines[i].Start && pos < lines[i].Start + lines[i].Duration)
            {
                res.Add(i);
            }
        }

        if (res.Count == 0)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (pos >= lines[i].Start) continue;
                matches = [i - 0.5f];
                return false;
            }
            matches = [lines.Count - 0.5f];
            return false;
        }
        
        matches = res.ToArray();
        return true;
    }
}