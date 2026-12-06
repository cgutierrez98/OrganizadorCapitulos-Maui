using System.Runtime.Versioning;
using organizadorCapitulos.Application.Services;
using Xunit;

namespace OrganizadorCapitulos.Tests
{
    [SupportedOSPlatform("windows10.0.17763.0")]
    public class EpisodePatternParserTests
    {
        // ── TryExtractSeasonEpisode ──────────────────────────────────────────

        [Theory]
        [InlineData("Breaking.Bad.S01E05.720p.mkv", 1, 5)]
        [InlineData("Game.of.Thrones.S08E06.1080p.mkv", 8, 6)]
        [InlineData("show.S1E1.mp4", 1, 1)]
        [InlineData("SHOW_S12E120.mkv", 12, 120)]
        public void TryExtractSeasonEpisode_SxEx_ExtractsCorrectly(string filename, int expectedSeason, int expectedEpisode)
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode(filename, out var season, out var episode);

            Assert.True(result);
            Assert.Equal(expectedSeason, season);
            Assert.Equal(expectedEpisode, episode);
        }

        [Theory]
        [InlineData("The.Wire.1x01.mkv", 1, 1)]
        [InlineData("Series.02x10.mp4", 2, 10)]
        [InlineData("anime.12x100.mkv", 12, 100)]
        public void TryExtractSeasonEpisode_NxNN_ExtractsCorrectly(string filename, int expectedSeason, int expectedEpisode)
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode(filename, out var season, out var episode);

            Assert.True(result);
            Assert.Equal(expectedSeason, season);
            Assert.Equal(expectedEpisode, episode);
        }

        [Theory]
        [InlineData("My.Show.Season 1 Episode 3.mkv", 1, 3)]
        [InlineData("Series.Season.2.Episode.12.mp4", 2, 12)]
        public void TryExtractSeasonEpisode_EnglishWords_ExtractsCorrectly(string filename, int expectedSeason, int expectedEpisode)
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode(filename, out var season, out var episode);

            Assert.True(result);
            Assert.Equal(expectedSeason, season);
            Assert.Equal(expectedEpisode, episode);
        }

        [Theory]
        [InlineData("Mi.Serie.Temporada 1 Capitulo 5.mkv", 1, 5)]
        [InlineData("serie.Temp.2.Cap.08.mp4", 2, 8)]
        public void TryExtractSeasonEpisode_SpanishWords_ExtractsCorrectly(string filename, int expectedSeason, int expectedEpisode)
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode(filename, out var season, out var episode);

            Assert.True(result);
            Assert.Equal(expectedSeason, season);
            Assert.Equal(expectedEpisode, episode);
        }

        [Theory]
        [InlineData("Naruto - 150 - episode title.mkv", 1, 150)]
        [InlineData("Dragon Ball Z - 055.mkv", 1, 55)]
        public void TryExtractSeasonEpisode_AbsoluteNumber_UsesSeason1(string filename, int expectedSeason, int expectedEpisode)
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode(filename, out var season, out var episode);

            Assert.True(result);
            Assert.Equal(expectedSeason, season);
            Assert.Equal(expectedEpisode, episode);
        }

        [Fact]
        public void TryExtractSeasonEpisode_DottedMovieYear_IsNotAnEpisode()
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode("The.Matrix.1999.1080p.BluRay.mkv", out var season, out var episode);

            Assert.False(result);
            Assert.Equal(0, season);
            Assert.Equal(0, episode);
        }

        [Fact]
        public void TryExtractSeasonEpisode_YearBeforeAbsoluteEpisode_UsesAbsoluteEpisode()
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode("Series.1999.150.mkv", out var season, out var episode);

            Assert.True(result);
            Assert.Equal(1, season);
            Assert.Equal(150, episode);
        }

        [Theory]
        [InlineData("just a movie name.mkv")]
        [InlineData("random file.mp4")]
        [InlineData("no numbers at all.avi")]
        public void TryExtractSeasonEpisode_NoPattern_ReturnsFalse(string filename)
        {
            var result = EpisodePatternParser.TryExtractSeasonEpisode(filename, out var season, out var episode);

            Assert.False(result);
            Assert.Equal(0, season);
            Assert.Equal(0, episode);
        }

        // ── ExtractPossibleTitle ─────────────────────────────────────────────

        [Fact]
        public void ExtractPossibleTitle_AfterSxEx_ReturnsTitlePart()
        {
            var title = EpisodePatternParser.ExtractPossibleTitle("Breaking.Bad.S01E05.Crazy.Handful.mkv");

            Assert.False(string.IsNullOrWhiteSpace(title));
        }

        [Fact]
        public void ExtractPossibleTitle_WithQualityTags_StripsQualityTags()
        {
            var title = EpisodePatternParser.ExtractPossibleTitle("show.S02E03.1080p.WEB-DL.x264.mkv");

            Assert.DoesNotContain("1080p", title, System.StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("WEB-DL", title, System.StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("x264", title, System.StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void ExtractPossibleTitle_ExtensionRemoved_ResultHasNoExtension()
        {
            var title = EpisodePatternParser.ExtractPossibleTitle("show.S01E01.some.title.mkv");

            Assert.DoesNotContain(".mkv", title, System.StringComparison.OrdinalIgnoreCase);
        }

        // ── Year and Movie Extraction ────────────────────────────────────────

        [Theory]
        [InlineData("Inception.2010.1080p.BluRay.mkv", 2010)]
        [InlineData("The Matrix (1999) [1080p].mp4", 1999)]
        [InlineData("interstellar.2014.avi", 2014)]
        public void TryExtractYear_HasYear_ExtractsYearCorrectly(string filename, int expectedYear)
        {
            var result = EpisodePatternParser.TryExtractYear(filename, out var year);

            Assert.True(result);
            Assert.Equal(expectedYear, year);
        }

        [Theory]
        [InlineData("Inception.2010.1080p.BluRay.mkv", "Inception")]
        [InlineData("The Matrix (1999) [1080p].mp4", "The Matrix")]
        [InlineData("interstellar.2014.avi", "interstellar")]
        public void ExtractMovieTitle_HasYearAndTags_StripsAndExtractsTitle(string filename, string expectedTitle)
        {
            var title = EpisodePatternParser.ExtractMovieTitle(filename);

            Assert.Equal(expectedTitle, title, ignoreCase: true);
        }

        // ── Real-World Series, Spanish, Resolution & Folder Context ──────────

        [Theory]
        [InlineData("La.Casa.de.Papel.T02E04.El.Plan.1080p.NF.WEB-DL.DDP5.1.H.264.mkv", "La Casa de Papel", 2, 4, "El Plan")]
        [InlineData("Mi Serie Temporada 2 Capítulo 07 - El Regreso.mkv", "Mi Serie", 2, 7, "El Regreso")]
        [InlineData("Mi.Serie.Temp. 1 - Cap. 5 - Piloto.mkv", "Mi Serie", 1, 5, "Piloto")]
        [InlineData("Breaking.Bad.S01E05.Crazy.Handful.Of.Nothin.1080p.BluRay.x264.mkv", "Breaking Bad", 1, 5, "Crazy Handful Of Nothin")]
        [InlineData("Breaking Bad (2008) - 1x5 - Gray Matter.mkv", "Breaking Bad", 1, 5, "Gray Matter")]
        [InlineData("[SubsPlease] Shingeki no Kyojin - 75 (1080p) [A1B2C3D4].mkv", "Shingeki no Kyojin", 1, 75, "")]
        [InlineData("S01E05 - Breaking Bad - Pilot.mkv", "Breaking Bad", 1, 5, "Pilot")]
        public void ParseFilename_ComplexRealWorldNames_ExtractsAllFieldsAccurately(
            string filename, string expectedSeries, int expectedSeason, int expectedEpisode, string expectedEpTitle)
        {
            var parsed = EpisodePatternParser.ParseFilename(filename);

            Assert.True(parsed.IsEpisode);
            Assert.Equal(expectedSeries, parsed.SeriesTitle);
            Assert.Equal(expectedSeason, parsed.Season);
            Assert.Equal(expectedEpisode, parsed.Episode);
            Assert.Equal(expectedEpTitle, parsed.EpisodeTitle);
        }

        [Fact]
        public void ParseFilename_Resolution1920x1080_IsNotMisdetectedAsSeasonEpisode()
        {
            var parsed = EpisodePatternParser.ParseFilename("The.Matrix.1999.1920x1080.x265.10bit.mkv");

            Assert.False(parsed.IsEpisode);
            Assert.True(parsed.IsMovie);
            Assert.Equal(1999, parsed.Year);
            Assert.Equal("The Matrix", parsed.SeriesTitle);
        }

        [Fact]
        public void ParseFromPath_InfersSeriesAndSeasonFromParentFolders()
        {
            var parsed = EpisodePatternParser.ParseFromPath(@"D:\Series\Breaking Bad\Temporada 02\05 - Breakage.mkv");

            Assert.True(parsed.IsEpisode);
            Assert.Equal("Breaking Bad", parsed.SeriesTitle);
            Assert.Equal(2, parsed.Season);
            Assert.Equal(5, parsed.Episode);
            Assert.Equal("Breakage", parsed.EpisodeTitle);
        }

        [Fact]
        public void ParseFromPath_CodeAtStart_InfersSeriesFromParentFolder()
        {
            var parsed = EpisodePatternParser.ParseFromPath(@"D:\Series\Dark\Season 1\S01E03 - Past and Present.mkv");

            Assert.True(parsed.IsEpisode);
            Assert.Equal("Dark", parsed.SeriesTitle);
            Assert.Equal(1, parsed.Season);
            Assert.Equal(3, parsed.Episode);
            Assert.Equal("Past and Present", parsed.EpisodeTitle);
        }
    }
}
