using Cirrus.Models.Business.Lyrics;
using Markdig.Parsers;
using Microsoft.Extensions.FileProviders;
using System.Buffers;
using static Cirrus.Extensions.LyricsExtensions;

namespace Cirrus.Helpers
{
    public static class LrcHelper
    {
        public static List<LyricLine> ParseLyrics(string input, TimeSpan trackDuration)
        {
            var lines = new List<LyricLine>();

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
            var lyricsList = ParseOnlyLyrics(lyricsSpan, trackDuration);

            lines.AddRange(lyricsList);
            return lines;
        }
        public static List<LyricLine> ParseOnlyLyrics(ReadOnlySpan<char> input, TimeSpan trackDuration)
        {
            var lines = new List<LyricLine>();
            var attributeName = string.Empty;
            var curStateStartPosition = 0;
            var timeCalculationCache = 0;
            var curTimestamps = ArrayPool<int>.Shared.Rent(64); // Max Count
            int curTimestamp = 0;
            int currentTimestampPosition = 0;
            var offset = 0;
            var reachesEnd = false;
            var lastCharacterIsLineBreak = false;
            var state = CurrentState.None;
            var timeStampType = TimeStampType.None;
            for (var i = 0; i < input.Length; i++)
            {
                ref readonly var curChar = ref input[i];
                // 剥离开, 方便 分支预测
                if (state == CurrentState.Lyric)
                {
                    if (curChar != '\n' && curChar != '\r' && i + 1 < input.Length)
                    {
                        continue;
                    }
                    else
                    {
                        if (i + 1 < input.Length)
                        {
                            for (int j = 0; j < curTimestamps.Length; j++)
                            {
                                if (curTimestamps[j] == -1) break;
                                lines.Add(new LyricLine
                                {
                                    FallbackText = input.Slice(curStateStartPosition + 1, i - curStateStartPosition - 1).ToString().Trim(),
                                    Start = TimeSpan.FromMilliseconds(curTimestamps[j] - offset)
                                });
                            }
                            if (input[i + 1] == '\n' || input[i + 1] == '\r') i++;
                            currentTimestampPosition = 0;
                            // Change State
                            state = CurrentState.None;
                            continue;
                        }
                        if (i + 1 == input.Length)
                        {
                            reachesEnd = true;
                            if (curChar == '\r' || curChar == '\n')
                            {
                                lastCharacterIsLineBreak = true;
                            }
                        }
                    }
                }
                if (reachesEnd && state == CurrentState.Lyric)
                {
                    for (int j = 0; j < curTimestamps.Length; j++)
                    {
                        if (curTimestamps[j] == -1) break;
                        lines.Add(new LyricLine
                        {
                            FallbackText = input.Slice(curStateStartPosition + 1, i - curStateStartPosition - (lastCharacterIsLineBreak ? 1 : 0)).ToString().Trim(),
                            Start = TimeSpan.FromMilliseconds(curTimestamps[j] - offset)
                        });
                    }
                    continue;
                }
                switch (state)
                {
                    case CurrentState.PossiblyLyric:
                        if (curChar == '[')
                        {
                            state = CurrentState.AwaitingStateLyric;
                        }
                        else
                        {
                            i -= 1;
                            state = CurrentState.Lyric;
                        }

                        break;
                    case CurrentState.None:
                        Array.Fill(curTimestamps, -1);
                        if (curChar == '[')
                        {
                            state = CurrentState.AwaitingState;
                        }

                        break;
                    case CurrentState.AwaitingState:
                        if ('0' <= curChar && curChar <= '9')
                        {
                            // Time
                            state = CurrentState.Timestamp;
                            timeStampType = TimeStampType.Minutes;
                            curStateStartPosition = i;
                            curTimestamp = 0;
                            i--;
                        }
                        else
                        {
                            state = CurrentState.Attribute;
                            curStateStartPosition = i;
                        }

                        break;
                    case CurrentState.AwaitingStateLyric:
                        if ('0' <= curChar && curChar <= '9')
                        {
                            // Time
                            state = CurrentState.Timestamp;
                            timeStampType = TimeStampType.Minutes;
                            curStateStartPosition = i;
                            curTimestamp = 0;
                            i--;
                        }
                        else
                        {
                            state = CurrentState.Lyric;
                            curStateStartPosition = i - 2;
                        }

                        break;
                    case CurrentState.Attribute:
                        if (curChar == ':')
                        {
                            attributeName = input[curStateStartPosition..i].ToString();
                            curStateStartPosition = i + 1;
                            state = CurrentState.AttributeContent;
                        }

                        break;
                    case CurrentState.AttributeContent:
                        if (curChar == ']')
                        {
                            if (attributeName == "offset")
                            {
                                offset = timeCalculationCache;
                                timeCalculationCache = 0;
                            }
                            attributeName = string.Empty;
                            state = CurrentState.None;
                            break;
                        }
                        if (attributeName == "offset")
                        {
                            timeCalculationCache = timeCalculationCache * 10 + curChar - '0';
                            continue;
                        }
                        break;
                    case CurrentState.Timestamp:
                        if (timeStampType == TimeStampType.Milliseconds)
                        {
                            if (curChar != ']')
                            {
                                timeCalculationCache = timeCalculationCache * 10 + curChar - '0';
                                continue;
                            }
                            else
                            {
                                var pow = i - curStateStartPosition - 1; // 几位小数
                                curTimestamp += timeCalculationCache * (int)Math.Pow(10, 3 - pow);
                                if (currentTimestampPosition + 1 >= curTimestamps.Length)
                                    curTimestamps = ExtendIntArrayPool(curTimestamps);
                                curTimestamps[currentTimestampPosition++] = curTimestamp;
                                timeStampType = TimeStampType.None;
                                timeCalculationCache = 0;
                                curStateStartPosition = i;
                                curTimestamp = 0;
                                state = CurrentState.PossiblyLyric;
                                continue;
                            }
                        }
                        switch (curChar)
                        {
                            case ':':
                            case '.':
                                if (timeStampType == TimeStampType.Minutes)
                                {
                                    curTimestamp = (curTimestamp + timeCalculationCache) * 60;
                                    timeCalculationCache = 0;
                                    timeStampType = TimeStampType.Seconds;
                                    continue;
                                }
                                if (timeStampType == TimeStampType.Seconds)
                                {
                                    curTimestamp = (curTimestamp + timeCalculationCache) * 1000;
                                    curStateStartPosition = i;
                                    timeCalculationCache = 0;
                                    timeStampType = TimeStampType.Milliseconds;
                                    continue;
                                }
                                throw new ArgumentOutOfRangeException();
                            case ']':
                                // 无毫秒数需要从此跳出
                                if (currentTimestampPosition + 1 >= curTimestamps.Length)
                                    curTimestamps = ExtendIntArrayPool(curTimestamps);
                                curTimestamps[currentTimestampPosition++] = (curTimestamp + timeCalculationCache) * 1000;
                                timeCalculationCache = 0;
                                curStateStartPosition = i;
                                curTimestamp = 0;
                                state = CurrentState.PossiblyLyric;
                                timeStampType = TimeStampType.None;
                                continue;
                            default:
                                timeCalculationCache = timeCalculationCache * 10 + curChar - '0';
                                break;
                        }

                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }

            ArrayPool<int>.Shared.Return(curTimestamps);
            lines.Sort();
            for (int j = 0; j < lines.Count; j++)
            {
                if (j + 1 < lines.Count)
                {
                    lines[j].Duration = lines[j + 1].Start - lines[j].Start;
                }
                else
                {
                    lines[j].Duration = trackDuration - lines[j].Start;
                }
            }
            return lines;
        }

        private enum CurrentState
        {
            None,
            AwaitingState,
            AwaitingStateLyric,
            Attribute,
            AttributeContent,
            Timestamp,
            PossiblyLyric,
            Lyric
        }

        private enum TimeStampType
        {
            Minutes,
            Seconds,
            Milliseconds,
            None
        }

        private static int[] ExtendIntArrayPool(int[] oldArray)
        {
            int newSize = oldArray.Length * 2;
            int[] newArray = ArrayPool<int>.Shared.Rent(newSize);

            Array.Fill(newArray, -1);
            Array.Copy(oldArray, newArray, Math.Min(oldArray.Length, newSize));
            ArrayPool<int>.Shared.Return(oldArray);

            return newArray;
        }
    }
}