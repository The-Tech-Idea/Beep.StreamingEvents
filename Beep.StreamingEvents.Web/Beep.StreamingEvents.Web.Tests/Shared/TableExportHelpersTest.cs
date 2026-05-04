using System.Text.Json;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Shared;

public sealed class TableExportHelpersTest
{
    private sealed record SampleRow(string Name, string? Note, int Count);

    [Fact]
    public void ToCsv_QuotesSpecialCharacters_AndIncludesHeaders()
    {
        var csv = TableExportHelpers.ToCsv(
            [new SampleRow("alpha", "comma,quote\"line\r\nbreak", 2)],
            [
                new TableExportColumn<SampleRow>("Name", row => row.Name),
                new TableExportColumn<SampleRow>("Note", row => row.Note),
                new TableExportColumn<SampleRow>("Count", row => row.Count),
            ]);

        Assert.Equal(
            "Name,Note,Count\r\nalpha,\"comma,quote\"\"line\r\nbreak\",2\r\n",
            csv);
    }

    [Fact]
    public void ToJson_UsesProjectedColumnNamesAndValues()
    {
        var json = TableExportHelpers.ToJson(
            [new SampleRow("alpha", null, 2)],
            [
                new TableExportColumn<SampleRow>("Name", row => row.Name),
                new TableExportColumn<SampleRow>("Count", row => row.Count),
            ]);

        using var document = JsonDocument.Parse(json);
        var row = document.RootElement[0];

        Assert.Equal("alpha", row.GetProperty("Name").GetString());
        Assert.Equal(2, row.GetProperty("Count").GetInt32());
    }

    [Fact]
    public void BuildFileName_NormalizesBaseNameAndExtension()
    {
        var fileName = TableExportHelpers.BuildFileName(
            "Cluster Nodes",
            ".csv",
            new DateTimeOffset(2026, 4, 12, 13, 14, 15, TimeSpan.Zero));

        Assert.Equal("cluster-nodes-20260412-131415.csv", fileName);
    }

    [Fact]
    public void ToJson_ValueSerializesObjectGraph()
    {
        var json = TableExportHelpers.ToJson(new
        {
            ExportedAtUtc = new DateTimeOffset(2026, 4, 12, 13, 14, 15, TimeSpan.Zero),
            Rows = new[]
            {
                new SampleRow("alpha", null, 2),
            },
        });

        using var document = JsonDocument.Parse(json);

        Assert.Equal("2026-04-12T13:14:15+00:00", document.RootElement.GetProperty("ExportedAtUtc").GetString());
        Assert.Equal("alpha", document.RootElement.GetProperty("Rows")[0].GetProperty("Name").GetString());
    }
}