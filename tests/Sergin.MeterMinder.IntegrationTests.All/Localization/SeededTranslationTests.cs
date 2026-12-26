using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Localization;

/// <summary>The Persian rows of <c>dev-seed.sql</c> translate the text catalog as it is now: every key, and nothing else.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed partial class SeededTranslationTests(SerginWebApiFactory<Program> factory)
{
    private readonly SeededRow[] rows = ReadRows();

    [Fact]
    public void Persian_rows_cover_exactly_the_catalog()
        => Assert.Equal(
            EnglishTexts().Keys.Order(StringComparer.Ordinal),
            rows.Select(row => row.Key).Order(StringComparer.Ordinal));

    [Fact]
    public void Persian_rows_name_the_current_English_text()
    {
        Dictionary<string, string> english = EnglishTexts();

        Assert.Empty(rows.Where(row => english.TryGetValue(row.Key, out string? text) && text != row.Source).Select(row => row.Key));
    }

    [Fact]
    public void Persian_rows_use_the_placeholders_of_the_English_text()
        => Assert.Empty(rows.Where(row => !TextPlaceholders.In(row.Text).SetEquals(TextPlaceholders.In(row.Source))).Select(row => row.Key));

    private Dictionary<string, string> EnglishTexts()
        => factory.Services.GetRequiredService<TextCatalog>().Entries
            .ToDictionary(entry => entry.Definition.Key.Value, entry => entry.Definition.Default, StringComparer.Ordinal);

    private static SeededRow[] ReadRows()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !System.IO.File.Exists(SeedIn(directory)))
        {
            directory = Path.GetDirectoryName(directory);
        }

        Assert.NotNull(directory);

        return
        [
            .. RowPattern().Matches(System.IO.File.ReadAllText(SeedIn(directory))).Select(match => new SeededRow(
                match.Groups["key"].Value, Unquote(match.Groups["text"].Value), Unquote(match.Groups["source"].Value))),
        ];
    }

    private static string SeedIn(string directory) => Path.Combine(directory, "docker-compose", ".files", "seed", "dev-seed.sql");

    private static string Unquote(string sql) => sql.Replace("''", "'", StringComparison.Ordinal);

    [GeneratedRegex(@"^\s*\('fa','(?<key>[^']+)','(?<text>(?:[^']|'')*)','(?<source>(?:[^']|'')*)'\)", RegexOptions.Multiline)]
    private static partial Regex RowPattern();

    private sealed record SeededRow(string Key, string Text, string Source);
}
