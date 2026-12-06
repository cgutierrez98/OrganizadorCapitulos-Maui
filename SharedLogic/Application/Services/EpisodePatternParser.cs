using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace organizadorCapitulos.Application.Services
{
    public sealed record ParsedMediaInfo(
        bool IsEpisode,
        bool IsMovie,
        string SeriesTitle,
        int Season,
        int Episode,
        string EpisodeTitle,
        int Year,
        bool HasExplicitSeason);

    /// <summary>
    /// Parses series name, season/episode numbers, episode title, and movie year from video filenames and folder paths.
    /// </summary>
    public static partial class EpisodePatternParser
    {
        private const int MaxInputLength = 800;

        private static readonly FrozenSet<string> QualityTokens = new[]
        {
            // Resolution
            "2160p", "1080p", "1080i", "720p", "576p", "480p", "360p", "4k", "8k", "uhd", "fhd", "hd", "sd",
            // HDR / Video
            "hdr", "hdr10", "hdr10plus", "dv", "dovi", "dolby", "vision", "10bit", "8bit", "12bit", "remux", "hybrid",
            // Source
            "web-dl", "webdl", "webrip", "web", "hdtv", "hdtvrip", "pdtv", "dsr", "dvb", "satrip",
            "bluray", "bdrip", "brrip", "blu-ray", "dvdrip", "dvdr", "dvd", "hdrip", "microhd", "bdremux",
            "cam", "ts", "tc", "hdcam", "hdts",
            // Codec
            "x264", "x265", "hevc", "h264", "h265", "avc", "xvid", "divx", "vp9", "av1", "mpeg2",
            // Audio
            "aac", "aac2", "ac3", "eac3", "ddp", "dd", "dts", "dts-hd", "dtshd", "flac", "mp3", "atmos", "truehd",
            "opus", "vorbis", "lpcm", "pcm", "stereo", "dual", "multi", "surround", "vose", "vos", "subtitulado",
            // Language
            "spa", "esp", "es", "eng", "en", "spanish", "english", "latino", "castellano", "espanol", "español",
            "sub", "subs", "subbed", "engsub", "spasub", "ita", "fre", "ger", "jpn", "jap",
            // Container
            "mkv", "mp4", "avi", "wmv", "m4v", "mov", "flv", "webm", "mpeg",
            // Streaming
            "amzn", "nf", "netflix", "dsnp", "atvp", "hmax", "hulu", "pcok", "max", "cr", "crunchyroll",
            "amazon", "disney", "hbo", "appletv", "sky", "movistar", "atresplayer",
            // Misc
            "repack", "proper", "real", "rerip", "internal", "limited", "unrated",
            "extended", "complete", "completa", "final", "uncut", "dc", "imax", "directors", "cut"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        private static readonly FrozenSet<string> GenericFolderNames = new[]
        {
            "desktop", "escritorio", "downloads", "descargas", "videos", "vídeos", "movies", "peliculas", "películas",
            "series", "tv", "tv shows", "shows", "anime", "animes", "media", "multimedia", "library", "biblioteca",
            "temp", "tmp", "new folder", "nueva carpeta", "users", "usuarios", "onedrive", "documents", "documentos",
            "plex", "jellyfin", "emby", "kodi", "torrents", "incoming", "completed", "completados"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        private static readonly char[] TokenTrimChars = { '-', '_', '.', ',' };

        // ── Compiled / Source-Generated Regexes ──────────────────────────────

        [GeneratedRegex(@"\.(mkv|mp4|avi|wmv|flv|webm|mpeg|mov|m4v)$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex ExtensionRegex();

        [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)", RegexOptions.NonBacktracking)]
        private static partial Regex BracketsRegex();

        [GeneratedRegex(@"\b\d{3,4}x\d{3,4}\b", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex ResolutionDimensionsRegex();

        [GeneratedRegex(@"\b(?:H|X)[.\s]?26[45]\b", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex DottedCodecRegex();

        [GeneratedRegex(@"\b(?:DDP?|AC|EAC|AAC)[.\s]?\d(?:\.\d)?\b", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex AudioCodecWithChannelsRegex();

        [GeneratedRegex(@"^m?-?\d{3,4}[pi]$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex ResolutionTagTokenRegex();

        [GeneratedRegex(@"^\d\.\d$", RegexOptions.NonBacktracking)]
        private static partial Regex AudioChannelTokenRegex();

        [GeneratedRegex(@"^[a-z]{2,4}-[a-z]{2,6}(sub)?$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex CombinedLangTagTokenRegex();

        [GeneratedRegex(@"\b((?:19|20)\d{2})\b", RegexOptions.NonBacktracking)]
        private static partial Regex YearRegex();

        // Pattern 1: S01E05, S1E5, S01.E05, S01 E05, S01-E05, S01E05-E06
        [GeneratedRegex(@"(?<![A-Za-z0-9])[Ss](\d{1,2})[.\s_-]*[Ee](\d{1,3})(?:[.\s_-]*-?[Ee]?\d{1,3})?(?![A-Za-z0-9])", RegexOptions.IgnoreCase)]
        private static partial Regex SxExRegex();

        // Pattern 2: T01E05, T1E5, T01C05, T1x05 (Spanish shorthand)
        [GeneratedRegex(@"(?<![A-Za-z0-9])[Tt](\d{1,2})[.\s_-]*(?:[EeCcXx])(\d{1,3})(?![A-Za-z0-9])", RegexOptions.IgnoreCase)]
        private static partial Regex TxExRegex();

        // Pattern 3: 1x01, 01x05, 1x5 (never matches 1920x1080 because of digit boundaries)
        [GeneratedRegex(@"(?<!\d)(\d{1,2})x(\d{1,3})(?!\d)", RegexOptions.IgnoreCase)]
        private static partial Regex NxNnRegex();

        // Pattern 4: Season 1 Episode 5, Season.01.Episode.05
        [GeneratedRegex(@"\bSeason[.\s_-]*(\d{1,2})[.\s_-]+(?:Episode|Ep)[.\s_-]*(\d{1,3})\b", RegexOptions.IgnoreCase)]
        private static partial Regex SeasonEpisodeWordRegex();

        // Pattern 5: Temporada 1 Capítulo 5, Temp. 2 - Cap. 08, Temporada 1 Episodio 3
        [GeneratedRegex(@"\b(?:Temporada|Temp)[.\s_-]*(\d{1,2})[.\s_-]+(?:Cap[ií]tulo|Cap|Episodio|Ep)[.\s_-]*(\d{1,3})\b", RegexOptions.IgnoreCase)]
        private static partial Regex SpanishRegex();

        // Pattern 6: Standalone Cap / Capítulo / Episodio / Ep (without season in filename -> season 1 or folder)
        [GeneratedRegex(@"\b(?:Cap[ií]tulo|Cap|Episodio|Ep)[.\s_-]*(\d{1,3})\b", RegexOptions.IgnoreCase)]
        private static partial Regex StandaloneEpisodeWordRegex();

        // Pattern 7: Standalone E05 / E12 when preceded by separator/start
        [GeneratedRegex(@"(?:^|[.\s_-])[Ee](\d{2,3})(?=$|[.\s_-])")]
        private static partial Regex StandaloneERegex();

        // Pattern 8: Dash-delimited episode number ("Show Name - 05 - Title" or "Show Name - 150")
        [GeneratedRegex(@"(?:^|\s)-\s*(\d{1,4})(?=$|\s|[-._])")]
        private static partial Regex DashEpisodeRegex();

        // Pattern 9: Leading episode number ("05 - Pilot" or "012.Title")
        [GeneratedRegex(@"^(\d{1,3})(?=[.\s_-]+|$)")]
        private static partial Regex LeadingEpisodeRegex();

        // Pattern 10: General absolute episode number fallback ("GreatAnime.012" or "Series.1999.150")
        [GeneratedRegex(@"(?<=[.\s_-])(\d{2,4})(?=$|[.\s_-])")]
        private static partial Regex AbsoluteNumberRegex();

        // Folder season detector: "Temporada 02", "Season 2", "S02", "T2", "Temp 1", "Especiales"
        [GeneratedRegex(@"^(?:Temporada|Temp|Season|S|T)[.\s_-]*(\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex FolderSeasonRegex();

        [GeneratedRegex(@"^(?:Especiales|Specials|OVA|OVAs)$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
        private static partial Regex FolderSpecialsRegex();

        [GeneratedRegex(@"\(\s*\)", RegexOptions.NonBacktracking)]
        private static partial Regex EmptyParensRegex();

        [GeneratedRegex(@"\[\s*\]", RegexOptions.NonBacktracking)]
        private static partial Regex EmptyBracketsRegex();

        [GeneratedRegex(@"\s*-\s*", RegexOptions.NonBacktracking)]
        private static partial Regex DashWithSpacesRegex();

        [GeneratedRegex(@"\s{2,}", RegexOptions.NonBacktracking)]
        private static partial Regex MultiSpaceRegex();

        [GeneratedRegex(@"\s+(?:19|20)\d{2}\s*$", RegexOptions.NonBacktracking)]
        private static partial Regex TrailingYearRegex();

        // ── Core Unified Parsing API ─────────────────────────────────────────

        public static ParsedMediaInfo ParseFilename(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                return new ParsedMediaInfo(false, false, string.Empty, 0, 0, string.Empty, 0, false);
            }

            if (filename.Length > MaxInputLength)
            {
                filename = filename[..MaxInputLength];
            }

            // Work on filename only in case a path was passed
            string baseFileName = Path.GetFileName(filename);
            string withoutExt = ExtensionRegex().Replace(baseFileName, string.Empty);

            // Extract year before stripping brackets (years are often in "(2010)")
            bool hasYear = TryExtractYear(withoutExt, out int detectedYear);

            // Clean noise that causes false numeric matches (dimensions, dotted codecs, brackets)
            string stripped = BracketsRegex().Replace(withoutExt, " ");
            stripped = ResolutionDimensionsRegex().Replace(stripped, " ");
            stripped = DottedCodecRegex().Replace(stripped, " ");
            stripped = AudioCodecWithChannelsRegex().Replace(stripped, " ");

            // Try explicit Season + Episode patterns first (highest confidence)
            if (TryMatchSeasonEpisode(stripped, out int season, out int episode, out int matchIndex, out int matchLength, out bool hasExplicitSeason))
            {
                string beforeCode = stripped[..matchIndex];
                string afterCode = stripped[(matchIndex + matchLength)..];

                ExtractTitlesAroundCode(beforeCode, afterCode, out string seriesTitle, out string episodeTitle);

                return new ParsedMediaInfo(
                    IsEpisode: true,
                    IsMovie: false,
                    SeriesTitle: seriesTitle,
                    Season: season,
                    Episode: episode,
                    EpisodeTitle: episodeTitle,
                    Year: hasYear ? detectedYear : 0,
                    HasExplicitSeason: hasExplicitSeason);
            }

            // Try episode-only patterns (Cap 05, Ep 05, Show - 05, 05 - Title, GreatAnime.012)
            if (TryMatchEpisodeOnly(stripped, hasYear, detectedYear, out episode, out matchIndex, out matchLength))
            {
                string beforeCode = stripped[..matchIndex];
                string afterCode = stripped[(matchIndex + matchLength)..];

                ExtractTitlesAroundCode(beforeCode, afterCode, out string seriesTitle, out string episodeTitle);

                return new ParsedMediaInfo(
                    IsEpisode: true,
                    IsMovie: false,
                    SeriesTitle: seriesTitle,
                    Season: 1,
                    Episode: episode,
                    EpisodeTitle: episodeTitle,
                    Year: hasYear ? detectedYear : 0,
                    HasExplicitSeason: false);
            }

            // Fallback: Movie if a valid year is detected
            if (hasYear)
            {
                string movieTitle = ExtractMovieTitle(baseFileName);
                return new ParsedMediaInfo(
                    IsEpisode: false,
                    IsMovie: true,
                    SeriesTitle: movieTitle,
                    Season: 0,
                    Episode: 0,
                    EpisodeTitle: string.Empty,
                    Year: detectedYear,
                    HasExplicitSeason: false);
            }

            return new ParsedMediaInfo(false, false, string.Empty, 0, 0, string.Empty, 0, false);
        }

        public static ParsedMediaInfo ParseFromPath(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                return new ParsedMediaInfo(false, false, string.Empty, 0, 0, string.Empty, 0, false);
            }

            var parsed = ParseFilename(fullPath);

            string? directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directory))
            {
                return parsed;
            }

            var parentName = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(parentName))
            {
                return parsed;
            }

            int? folderSeason = TryParseFolderSeason(parentName);
            string? folderSeries = null;

            if (folderSeason.HasValue)
            {
                // Parent is a season folder (e.g., "Temporada 02") -> check grandparent for series name
                var grandParentDir = Path.GetDirectoryName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.IsNullOrWhiteSpace(grandParentDir))
                {
                    var grandParentName = Path.GetFileName(grandParentDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (!IsGenericFolderName(grandParentName))
                    {
                        folderSeries = CleanSeriesText(grandParentName);
                    }
                }
            }
            else if (!IsGenericFolderName(parentName))
            {
                folderSeries = CleanSeriesText(parentName);
            }

            if (!parsed.IsEpisode)
            {
                return parsed;
            }

            int finalSeason = parsed.HasExplicitSeason
                ? parsed.Season
                : (folderSeason ?? parsed.Season);

            string finalSeries = !string.IsNullOrWhiteSpace(parsed.SeriesTitle)
                ? parsed.SeriesTitle
                : (folderSeries ?? string.Empty);

            return parsed with
            {
                SeriesTitle = finalSeries,
                Season = finalSeason
            };
        }

        // ── Public Helper Methods (Preserved API) ────────────────────────────

        public static bool TryExtractYear(string filename, out int year)
        {
            year = 0;
            if (string.IsNullOrWhiteSpace(filename)) return false;

            var matches = YearRegex().Matches(filename);
            int? found = null;
            foreach (Match match in matches)
            {
                if (int.TryParse(match.Groups[1].Value, out int y) && y >= 1900 && y <= 2100)
                {
                    // Prefer the last valid year in the filename (e.g. "Blade Runner 2049 (2017)" -> 2017, or "2001 A Space Odyssey 1968" -> 1968)
                    if (y <= DateTime.Now.Year + 2)
                    {
                        found = y;
                    }
                    else if (!found.HasValue)
                    {
                        found = y;
                    }
                }
            }

            if (found.HasValue)
            {
                year = found.Value;
                return true;
            }
            return false;
        }

        public static string ExtractMovieTitle(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename)) return string.Empty;

            string name = ExtensionRegex().Replace(Path.GetFileName(filename), string.Empty);
            name = ResolutionDimensionsRegex().Replace(name, " ");
            name = DottedCodecRegex().Replace(name, " ");
            name = AudioCodecWithChannelsRegex().Replace(name, " ");
            name = BracketsRegex().Replace(name, " ");
            name = YearRegex().Replace(name, " ");

            string cleaned = CleanSeriesText(name);
            cleaned = EmptyParensRegex().Replace(cleaned, string.Empty);
            cleaned = EmptyBracketsRegex().Replace(cleaned, string.Empty);
            cleaned = DashWithSpacesRegex().Replace(cleaned, " ");
            cleaned = MultiSpaceRegex().Replace(cleaned, " ").Trim().Trim('-').Trim();

            return cleaned;
        }

        public static bool TryExtractSeasonEpisode(string filename, out int season, out int episode)
        {
            var parsed = ParseFilename(filename);
            if (parsed.IsEpisode)
            {
                season = parsed.Season;
                episode = parsed.Episode;
                return true;
            }

            season = 0;
            episode = 0;
            return false;
        }

        public static string ExtractSeriesTitle(string filename)
        {
            var parsed = ParseFilename(filename);
            if (!string.IsNullOrWhiteSpace(parsed.SeriesTitle))
            {
                return parsed.SeriesTitle;
            }

            return CleanSeriesText(ExtractPossibleTitle(filename));
        }

        public static string ExtractEpisodeTitle(string filename)
        {
            var parsed = ParseFilename(filename);
            return parsed.EpisodeTitle;
        }

        public static string ExtractPossibleTitle(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename)) return string.Empty;

            var parsed = ParseFilename(filename);
            if (!string.IsNullOrWhiteSpace(parsed.EpisodeTitle))
            {
                return parsed.EpisodeTitle;
            }
            if (!string.IsNullOrWhiteSpace(parsed.SeriesTitle))
            {
                return parsed.SeriesTitle;
            }

            string name = ExtensionRegex().Replace(Path.GetFileName(filename), string.Empty);
            name = BracketsRegex().Replace(name, " ");
            string cleaned = CleanSeriesText(name);

            var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length >= 2)
                return string.Join(" ", words.TakeLast(Math.Min(words.Length, 4))).Trim();

            return cleaned;
        }

        // ── Internal Matching Helpers ────────────────────────────────────────

        private static bool TryMatchSeasonEpisode(
            string text,
            out int season,
            out int episode,
            out int matchIndex,
            out int matchLength,
            out bool hasExplicitSeason)
        {
            season = 0;
            episode = 0;
            matchIndex = 0;
            matchLength = 0;
            hasExplicitSeason = true;

            Match match;

            match = SxExRegex().Match(text);
            if (match.Success)
            {
                season = int.Parse(match.Groups[1].Value);
                episode = int.Parse(match.Groups[2].Value);
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            match = TxExRegex().Match(text);
            if (match.Success)
            {
                season = int.Parse(match.Groups[1].Value);
                episode = int.Parse(match.Groups[2].Value);
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            match = NxNnRegex().Match(text);
            if (match.Success)
            {
                season = int.Parse(match.Groups[1].Value);
                episode = int.Parse(match.Groups[2].Value);
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            match = SeasonEpisodeWordRegex().Match(text);
            if (match.Success)
            {
                season = int.Parse(match.Groups[1].Value);
                episode = int.Parse(match.Groups[2].Value);
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            match = SpanishRegex().Match(text);
            if (match.Success)
            {
                season = int.Parse(match.Groups[1].Value);
                episode = int.Parse(match.Groups[2].Value);
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            hasExplicitSeason = false;
            return false;
        }

        private static bool TryMatchEpisodeOnly(
            string text,
            bool hasYear,
            int detectedYear,
            out int episode,
            out int matchIndex,
            out int matchLength)
        {
            episode = 0;
            matchIndex = 0;
            matchLength = 0;

            // Cap 05 / Capítulo 5 / Episodio 5 / Ep 05
            var match = StandaloneEpisodeWordRegex().Match(text);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int epWord) && epWord > 0)
            {
                episode = epWord;
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            // Standalone E05
            match = StandaloneERegex().Match(text);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int epE) && epE > 0)
            {
                episode = epE;
                matchIndex = match.Index;
                matchLength = match.Length;
                return true;
            }

            // Dash-delimited: "Show - 05 - Title" or "Show - 150"
            foreach (Match dashMatch in DashEpisodeRegex().Matches(text))
            {
                if (!int.TryParse(dashMatch.Groups[1].Value, out int epDash) || epDash <= 0) continue;
                if (IsLikelyNonEpisodeNumber(epDash, hasYear, detectedYear)) continue;

                episode = epDash;
                matchIndex = dashMatch.Index;
                matchLength = dashMatch.Length;
                return true;
            }

            // Leading number: "05 - Pilot" or "01.mkv"
            var leadingMatch = LeadingEpisodeRegex().Match(text.TrimStart());
            if (leadingMatch.Success && int.TryParse(leadingMatch.Groups[1].Value, out int epLead) && epLead > 0)
            {
                if (!IsLikelyNonEpisodeNumber(epLead, hasYear, detectedYear))
                {
                    episode = epLead;
                    matchIndex = text.IndexOf(leadingMatch.Value, StringComparison.Ordinal);
                    matchLength = leadingMatch.Length;
                    return true;
                }
            }

            // Strip quality tags before absolute number fallback so 720p/1080p/264/265 never match
            foreach (Match absMatch in AbsoluteNumberRegex().Matches(text))
            {
                if (!int.TryParse(absMatch.Groups[1].Value, out int epAbs) || epAbs <= 0) continue;
                if (IsLikelyNonEpisodeNumber(epAbs, hasYear, detectedYear)) continue;

                // Ensure it is not immediately followed by 'p'/'i'/'k'/'bit'/'fps' (already prevented by lookahead, double-safe)
                episode = epAbs;
                matchIndex = absMatch.Index;
                matchLength = absMatch.Length;
                return true;
            }

            return false;
        }

        private static bool IsLikelyNonEpisodeNumber(int value, bool hasYear, int detectedYear)
        {
            if (hasYear && value == detectedYear) return true;
            // Common years (1900-2099) are almost never absolute episode numbers unless explicitly prefixed (SxxExx/Cap)
            if (value >= 1900 && value <= 2099) return true;
            // Common codecs/resolutions accidentally bare
            if (value is 264 or 265 or 480 or 576 or 720 or 1080 or 2160) return true;
            return false;
        }

        private static void ExtractTitlesAroundCode(string beforeCode, string afterCode, out string seriesTitle, out string episodeTitle)
        {
            seriesTitle = CleanSeriesText(beforeCode);

            // Handle files that start with the episode code:
            // e.g. "S01E05 - Breaking Bad - Pilot" -> Series = "Breaking Bad", EpisodeTitle = "Pilot"
            // e.g. "S01E05 - Pilot" -> Series = "", EpisodeTitle = "Pilot" (series filled from parent folder if available)
            if (string.IsNullOrWhiteSpace(seriesTitle) && !string.IsNullOrWhiteSpace(afterCode))
            {
                var trimmedAfter = afterCode.Trim(' ', '.', '_', '-');
                var dashParts = trimmedAfter.Split(" - ", StringSplitOptions.RemoveEmptyEntries);
                if (dashParts.Length >= 2)
                {
                    seriesTitle = CleanSeriesText(dashParts[0]);
                    episodeTitle = CleanEpisodeTitleText(string.Join(" - ", dashParts.Skip(1)));
                    return;
                }
            }

            episodeTitle = CleanEpisodeTitleText(afterCode);
        }

        internal static bool IsQualityToken(string word)
        {
            var w = word.Trim(TokenTrimChars);
            if (w.Length == 0) return false;
            if (QualityTokens.Contains(w)) return true;
            if (ResolutionTagTokenRegex().IsMatch(w)) return true;
            if (AudioChannelTokenRegex().IsMatch(w)) return true;
            if (CombinedLangTagTokenRegex().IsMatch(w)) return true;
            return false;
        }

        internal static string CleanSeriesText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            string cleaned = BracketsRegex().Replace(text, " ");
            cleaned = ResolutionDimensionsRegex().Replace(cleaned, " ");
            cleaned = DottedCodecRegex().Replace(cleaned, " ");
            cleaned = AudioCodecWithChannelsRegex().Replace(cleaned, " ");
            cleaned = cleaned.Replace('_', ' ').Replace('.', ' ');

            var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>(words.Length);
            foreach (var word in words)
            {
                var trimmed = word.Trim(TokenTrimChars);
                if (trimmed.Length == 0) continue;
                if (IsQualityToken(trimmed)) continue;
                kept.Add(trimmed);
            }

            string result = string.Join(' ', kept);
            result = TrailingYearRegex().Replace(result, string.Empty);
            result = MultiSpaceRegex().Replace(result, " ").Trim().Trim('-', ' ').Trim();
            return result;
        }

        internal static string CleanEpisodeTitleText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            string cleaned = BracketsRegex().Replace(text, " ");
            cleaned = ResolutionDimensionsRegex().Replace(cleaned, " ");
            cleaned = DottedCodecRegex().Replace(cleaned, " ");
            cleaned = AudioCodecWithChannelsRegex().Replace(cleaned, " ");
            cleaned = cleaned.Replace('_', ' ').Replace('.', ' ');

            var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>(words.Length);
            foreach (var word in words)
            {
                var trimmed = word.Trim(TokenTrimChars);
                if (trimmed.Length == 0) continue;
                if (IsQualityToken(trimmed)) break; // Stop at first technical/release tag
                kept.Add(trimmed);
            }

            string result = string.Join(' ', kept);
            result = MultiSpaceRegex().Replace(result, " ").Trim().Trim('-', ' ').Trim();
            return result;
        }

        private static int? TryParseFolderSeason(string folderName)
        {
            var trimmed = folderName.Trim();
            if (FolderSpecialsRegex().IsMatch(trimmed))
            {
                return 0;
            }

            var match = FolderSeasonRegex().Match(trimmed);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int s))
            {
                return s;
            }

            return null;
        }

        private static bool IsGenericFolderName(string? folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName)) return true;
            var trimmed = folderName.Trim();
            if (trimmed.Length <= 2 || trimmed.EndsWith(':')) return true;
            return GenericFolderNames.Contains(trimmed);
        }
    }
}
