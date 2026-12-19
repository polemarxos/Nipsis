Imports System.Collections.Generic
Imports Xunit

Public Class UninstallExtrasTests

    <Fact>
    Public Sub Categories()
        Dim now As New Date(2026, 12, 19)
        Dim recentBig As New InstalledProgram With {.Name = "Game", .InstallDate = now.AddDays(-3), .SizeBytes = 2L * 1024 * 1024 * 1024, .LastUsed = now.AddDays(-1)}
        Dim oldUnused As New InstalledProgram With {.Name = "Old", .InstallDate = now.AddYears(-2), .SizeBytes = 10, .LastUsed = now.AddDays(-200)}
        Dim upd As New InstalledProgram With {.Name = "Security Update (KB5034441)", .Kind = ProgramKind.Update, .InstallDate = now}
        Dim app As New InstalledProgram With {.Name = "Calculator", .Kind = ProgramKind.StoreApp, .InstallDate = now.AddDays(-1)}
        Dim comp As New InstalledProgram With {.Name = "Runtime", .Kind = ProgramKind.Component}

        Assert.True(UninstallCore.InCategory(recentBig, ProgramCategory.All, now))
        Assert.True(UninstallCore.InCategory(recentBig, ProgramCategory.Recent, now))
        Assert.True(UninstallCore.InCategory(recentBig, ProgramCategory.Large, now))
        Assert.False(UninstallCore.InCategory(recentBig, ProgramCategory.RarelyUsed, now))
        Assert.True(UninstallCore.IsNew(recentBig, now))

        Assert.False(UninstallCore.InCategory(oldUnused, ProgramCategory.Recent, now))
        Assert.True(UninstallCore.InCategory(oldUnused, ProgramCategory.RarelyUsed, now))
        Assert.False(UninstallCore.IsNew(oldUnused, now))

        Assert.False(UninstallCore.InCategory(upd, ProgramCategory.All, now))
        Assert.True(UninstallCore.InCategory(upd, ProgramCategory.Updates, now))
        Assert.False(UninstallCore.InCategory(upd, ProgramCategory.Recent, now))

        Assert.False(UninstallCore.InCategory(app, ProgramCategory.All, now))
        Assert.True(UninstallCore.InCategory(app, ProgramCategory.StoreApps, now))
        Assert.True(UninstallCore.InCategory(app, ProgramCategory.Recent, now))

        Assert.True(UninstallCore.InCategory(comp, ProgramCategory.Components, now))
        Assert.False(UninstallCore.InCategory(comp, ProgramCategory.All, now))
    End Sub

    <Fact>
    Public Sub IconPaths()
        Assert.Equal("C:\App\app.exe", UninstallCore.IconFile("""C:\App\app.exe"",0"))
        Assert.Equal("C:\App\app.exe", UninstallCore.IconFile("C:\App\app.exe,2"))
        Assert.Equal(2, UninstallCore.IconIndex("C:\App\app.exe,2"))
        Assert.Equal(-101, UninstallCore.IconIndex("C:\App\app.dll,-101"))
        Assert.Equal("C:\App\app.ico", UninstallCore.IconFile("C:\App\app.ico"))
        Assert.Equal(0, UninstallCore.IconIndex("C:\App\app.ico"))
        Assert.Equal("", UninstallCore.IconFile(""))
    End Sub

    <Fact>
    Public Sub StorePublisherNames()
        Assert.Equal("Microsoft Corporation", UninstallCore.PublisherFromCertificate("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"))
        Assert.Equal("Spotify AB", UninstallCore.PublisherFromCertificate("CN=453637B3-4E12-4CDF-B0D3-2A3C863BF6EF, O=""Spotify AB"", C=SE"))
        Assert.Equal("Some Dev", UninstallCore.PublisherFromCertificate("CN=Some Dev"))
    End Sub

    <Fact>
    Public Sub MicrosoftUpdatesAreRecognised()
        Assert.True(WingetCore.IsMicrosoft(New WingetUpdate With {.Id = "Microsoft.VCRedist.2015+.x64", .Name = "Microsoft Visual C++ v14 Redistributable"}))
        Assert.True(WingetCore.IsMicrosoft(New WingetUpdate With {.Id = "Microsoft.DotNet.DesktopRuntime.8", .Name = "Microsoft Windows Desktop Runtime"}))
        Assert.False(WingetCore.IsMicrosoft(New WingetUpdate With {.Id = "Git.Git", .Name = "Git"}))
        Assert.False(WingetCore.IsMicrosoft(New WingetUpdate With {.Id = "AnyDesk.AnyDesk", .Name = "AnyDesk"}))
    End Sub
End Class
