using Cirrus.Models.Business.Lyrics;
using DynamicData;
using System.Text;
using static Cirrus.Extensions.LyricsExtensions;

namespace Cirrus.Helpers
{
    public static class YrcHelper
    {
        /// <summary>
        /// 解析 YRC 歌词 (可包含信息行)
        /// </summary>
        public static List<B2BLyricLine> ParseLyrics(string input)
        {
            var lines = new List<B2BLyricLine>();

            // 处理信息行
            var i = 0;
            for (; i < input.Length; i++)
            {
                if (input[i] == '{')
                {
                    var endIndex = input.IndexOf('\n', i);
                    if (endIndex == -1) endIndex = input.Length;
                    i = endIndex;
                }
                else if (input[i] == '\n' || input[i] == '\r')
                {
                    continue;
                }
                else
                {
                    break;
                }
            }

            int j = input.Length - 1;
            while (j >= 0 && (input[j] == '\n' || input[j] == '\r')) j--;
            for (; j >= 0; j--)
            {
                if (input[j] == '}')
                {
                    // 按照原始逻辑，不解析末尾的信息行，只用于定位
                    var startIndex = input.LastIndexOf('\n', j);
                    if (startIndex == -1) startIndex = 0; else startIndex++;

                    j = startIndex - 1;
                }
                else if (input[j] == '\n' || input[j] == '\r')
                {
                    continue;
                }
                else
                {
                    break;
                }
            }
            if (j < i) j = i - 1;

            // 处理歌词行
            var lyricsSpan = input.AsSpan(i, j + 1 - i);
            var lyricsList = ParseOnlyLyrics(lyricsSpan);

            lines.AddRange(lyricsList);
            return lines;
        }

        /// <summary>
        /// 解析 YRC 歌词 (不含信息行)
        /// </summary>
        public static List<B2BLyricLine> ParseOnlyLyrics(ReadOnlySpan<char> input)
        {
            var lines = new List<B2BLyricLine>();
            var karaokeWordInfos = new List<LyricFragment>();
            var timeSpanBuilder = 0;
            var lyricStringBuilder = new StringBuilder();
            var wordTimespan = 0;
            var wordDuration = 0;
            var state = CurrentState.None;
            var reachesEnd = false;
            for (var i = 0; i < input.Length; i++)
            {
                if (i != input.Length)
                {
                    ref readonly var curChar = ref input[i];

                    if (curChar == '\n' || curChar == '\r' || i + 1 == input.Length)
                    {
                        if (i + 1 < input.Length)
                        {
                            if (input[i + 1] == '\n' || input[i + 1] == '\r') i++;
                            karaokeWordInfos.Add(
                                new LyricFragment 
                                { 
                                    Start = TimeSpan.FromMilliseconds(wordTimespan), 
                                    Duration = TimeSpan.FromMilliseconds(wordDuration), 
                                    Text = lyricStringBuilder.ToString() 
                                });
                            var start = karaokeWordInfos.FirstOrDefault()?.Start ?? TimeSpan.Zero;
                            var duration = karaokeWordInfos.LastOrDefault()?.Start + karaokeWordInfos.LastOrDefault()?.Duration - start ?? TimeSpan.Zero;
                            lines.Add(new B2BLyricLine(start, duration, karaokeWordInfos.ToList()));
                            karaokeWordInfos.Clear();
                            lyricStringBuilder.Clear();
                            state = CurrentState.None;
                            continue;
                        }
                        if (i + 1 == input.Length)
                        {
                            reachesEnd = true;
                        }
                    }
                    switch (curChar)
                    {
                        case '[':
                            if (state == CurrentState.Lyric)
                            {
                                if (i + 1 < input.Length)
                                {
                                    if (!char.IsNumber(input[i + 1])) break;
                                }
                            }
                            state = CurrentState.PossiblyLyricTimestamp;
                            continue;
                        case ',':
                            if (state == CurrentState.Lyric)
                            {
                                if (i + 1 < input.Length)
                                {
                                    if (!char.IsNumber(input[i + 1])) break;
                                }
                            }
                            if (state == CurrentState.LyricTimestamp)
                            {
                                state = CurrentState.PossiblyLyricDuration;
                                timeSpanBuilder = 0;
                            }
                            else if (state == CurrentState.WordTimestamp)
                            {
                                state = CurrentState.PossiblyWordDuration;
                                wordTimespan = timeSpanBuilder;
                                timeSpanBuilder = 0;
                            }
                            else
                            {
                                state = CurrentState.WordUnknownItem;
                                wordDuration = timeSpanBuilder;
                                timeSpanBuilder = 0;
                            }
                            continue;
                        case ']':
                            if (state == CurrentState.Lyric)
                            {
                                if (i + 1 < input.Length)
                                {
                                    if (!char.IsNumber(input[i + 1])) break;
                                }
                            }
                            state = CurrentState.None;
                            timeSpanBuilder = 0;
                            continue;
                        case '(':
                            if (state == CurrentState.Lyric)
                            {
                                if (i + 1 < input.Length)
                                {
                                    if (!char.IsNumber(input[i + 1])) break;
                                }
                                karaokeWordInfos.Add(
                                    new LyricFragment
                                    {
                                        Start = TimeSpan.FromMilliseconds(wordTimespan),
                                        Duration = TimeSpan.FromMilliseconds(wordDuration),
                                        Text = lyricStringBuilder.ToString()
                                    });
                                lyricStringBuilder.Clear();
                            }
                            state = CurrentState.PossiblyWordTimestamp;
                            continue;
                        case ')':
                            if (state == CurrentState.Lyric)
                            {
                                if (i + 1 < input.Length)
                                {
                                    if (!char.IsNumber(input[i + 1])) break;
                                }
                            }
                            state = CurrentState.Lyric;
                            continue;
                    }
                    switch (state)
                    {
                        case CurrentState.PossiblyLyricTimestamp:
                            if (char.IsNumber(curChar)) state = CurrentState.LyricTimestamp;
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.LyricTimestamp:
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.PossiblyWordTimestamp:
                            if (char.IsNumber(curChar)) state = CurrentState.WordTimestamp;
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.WordTimestamp:
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.PossiblyLyricDuration:
                            if (char.IsNumber(curChar)) state = CurrentState.LyricDuration;
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.LyricDuration:
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.PossiblyWordDuration:
                            if (char.IsNumber(curChar)) state = CurrentState.WordDuration;
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.WordDuration:
                            timeSpanBuilder *= 10;
                            timeSpanBuilder += curChar - '0';
                            break;
                        case CurrentState.Lyric:
                            if (reachesEnd && (input[i] == '\n' || input[i] == '\r')) break;
                            lyricStringBuilder.Append(curChar);
                            break;
                    }
                    if (reachesEnd)
                    {
                        karaokeWordInfos.Add(new LyricFragment { Start = TimeSpan.FromMilliseconds(wordTimespan), Duration = TimeSpan.FromMilliseconds(wordDuration), Text = lyricStringBuilder.ToString() });
                        var start = karaokeWordInfos.FirstOrDefault()?.Start ?? TimeSpan.Zero;
                        var duration = karaokeWordInfos.LastOrDefault()?.Start + karaokeWordInfos.LastOrDefault()?.Duration - start ?? TimeSpan.Zero;
                        lines.Add(new B2BLyricLine(start, duration, karaokeWordInfos.ToList()));
                        karaokeWordInfos.Clear();
                        lyricStringBuilder.Clear();
                    }
                }
            }
            return lines.Cast<B2BLyricLine>().ToList();
        }

        private enum CurrentState
        {
            None,
            LyricTimestamp,
            WordTimestamp,
            LyricDuration,
            WordDuration,
            WordUnknownItem,
            PossiblyLyricDuration,
            PossiblyWordDuration,
            PossiblyLyricTimestamp,
            PossiblyWordTimestamp,
            Lyric
        }
    }
}