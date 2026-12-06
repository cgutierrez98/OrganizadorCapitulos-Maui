using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using organizadorCapitulos.Application.Services;
using organizadorCapitulos.Core.Entities;
using organizadorCapitulos.Core.Interfaces.Services;

namespace organizadorCapitulos.Infrastructure.Services
{
    public sealed class NativeHeuristicAIService : IAIService
    {
        public bool IsAvailable() => true;

        public Task<string?> SuggestTitleAsync(string filePath, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return Task.FromResult<string?>(null);
            }

            var normalized = EpisodePatternParser.CleanSeriesText(Path.GetFileNameWithoutExtension(filePath));
            return Task.FromResult<string?>(normalized);
        }

        public Task<ChapterInfo?> AnalyzeFilenameAsync(string filename, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(filename))
            {
                return Task.FromResult<ChapterInfo?>(null);
            }

            bool hasDirectory = filename.Contains(Path.DirectorySeparatorChar) || filename.Contains(Path.AltDirectorySeparatorChar);
            var parsed = hasDirectory
                ? EpisodePatternParser.ParseFromPath(filename)
                : EpisodePatternParser.ParseFilename(filename);

            if (parsed.IsEpisode)
            {
                return Task.FromResult<ChapterInfo?>(new ChapterInfo
                {
                    Title = parsed.SeriesTitle,
                    Season = parsed.Season,
                    Episode = parsed.Episode,
                    EpisodeTitle = parsed.EpisodeTitle,
                    Year = parsed.Year
                });
            }

            if (parsed.IsMovie)
            {
                return Task.FromResult<ChapterInfo?>(new ChapterInfo
                {
                    Title = parsed.SeriesTitle,
                    Season = 0,
                    Episode = 0,
                    EpisodeTitle = string.Empty,
                    Year = parsed.Year
                });
            }

            // Fallback: return cleaned candidate title so user gets a starting point
            var candidate = EpisodePatternParser.CleanSeriesText(Path.GetFileNameWithoutExtension(filename));
            return Task.FromResult<ChapterInfo?>(new ChapterInfo
            {
                Title = candidate,
                Season = 0,
                Episode = 0,
                EpisodeTitle = string.Empty
            });
        }
    }
}
