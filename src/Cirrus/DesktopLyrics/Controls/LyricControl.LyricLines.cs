using Cirrus.Models.Business.Lyrics;

namespace Cirrus.DesktopLyrics.Controls;

partial class LyricControl
{
    private sealed class LyricLines
    {
        private LyricLine[] lines = [];
        private LyricLine? fallbackTitle;
        private LyricLine? fallbackArtist;
        private int currentIndex;
        private TimeSpan position;

        public object DrawingLocker { get; } = new();

        public bool IsTranslateEnabled { get; set; }
        public bool IsEmpty => lines.Length == 0;
        public LyricLine? MainLine => IsEmpty ? fallbackTitle : lines[currentIndex];
        public LyricLine? SecondaryLine => IsEmpty ? fallbackArtist : SecondaryLineIsTranslate ? MainLine : NextLine;
        public LyricLine? RemovingLine => currentIndex > 0 && !SecondaryLineIsTranslate ? lines[currentIndex - 1] : null;
        public bool SecondaryLineIsTranslate =>
            IsTranslateEnabled && !IsEmpty && !string.IsNullOrWhiteSpace(lines[currentIndex].Translation);

        private LyricLine? NextLine => currentIndex + 1 < lines.Length ? lines[currentIndex + 1] : null;
        public TimeSpan? NextLineStart => NextLine?.Start;

        public TimeSpan Position
        {
            get => position;
            set
            {
                position = value;
                if (IsEmpty) return;

                if ((currentIndex > 0 && position < lines[currentIndex].Start)
                    || (NextLineStart is { } nextStart && position >= nextStart))
                {
                    SelectCurrentLine();
                }
            }
        }

        public void SetLyrics(TrackLyrics? lyrics, string songName, string artists)
        {
            lines = lyrics?.Lines
                .Where(line => !string.IsNullOrWhiteSpace(line.FallbackText))
                .OrderBy(line => line.Start)
                .ToArray() ?? [];

            SelectCurrentLine();
            fallbackTitle = IsEmpty ? new LyricLine { FallbackText = songName } : null;
            fallbackArtist = IsEmpty ? new LyricLine { FallbackText = artists } : null;
        }

        private void SelectCurrentLine()
        {
            currentIndex = Math.Max(0, Array.FindLastIndex(lines, line => line.Start <= position));
        }
    }
}
