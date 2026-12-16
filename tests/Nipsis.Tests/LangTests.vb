Imports System.Text.RegularExpressions
Imports Xunit

Public Class LangTests
    <Fact>
    Public Sub GreekKeepsEveryPlaceholder()
        For Each kv In Lang.GreekTable()
            Dim en = Regex.Matches(kv.Key, "\{\d+\}").Select(Function(m) m.Value).OrderBy(Function(x) x).ToList()
            Dim el = Regex.Matches(kv.Value, "\{\d+\}").Select(Function(m) m.Value).OrderBy(Function(x) x).ToList()
            Assert.True(en.SequenceEqual(el), "Placeholders differ for: " & kv.Key)
            Assert.False(String.IsNullOrWhiteSpace(kv.Value), "Empty translation for: " & kv.Key)
        Next
    End Sub

    <Fact>
    Public Sub TrSwitchesLanguage()
        Lang.Init("el")
        Assert.Equal("Ρυθμίσεις", Lang.Tr("Settings"))
        Assert.Equal("text not in the table", Lang.Tr("text not in the table"))
        Lang.Init("en")
        Assert.Equal("Settings", Lang.Tr("Settings"))
    End Sub

    <Fact>
    Public Sub BytesAreReadable()
        Lang.Init("en")
        Assert.Equal("0 B", Fmt.Bytes(0))
        Assert.Equal("1.5 KB", Fmt.Bytes(1536))
        Assert.Equal("100 MB", Fmt.Bytes(100L * 1024 * 1024))
        Assert.Equal("2 GB", Fmt.Bytes(2L * 1024 * 1024 * 1024))
    End Sub
End Class
