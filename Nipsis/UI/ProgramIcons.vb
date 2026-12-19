Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>The icons of installed programs: their registered icon, a Store app's logo, or the icon of their main .exe.</summary>
Public Module ProgramIcons

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Private Function PrivateExtractIcons(file As String, index As Integer, cx As Integer, cy As Integer, ByRef icon As IntPtr, ByRef id As Integer,
                                         count As Integer, flags As Integer) As Integer
    End Function

    <DllImport("user32.dll")>
    Private Function DestroyIcon(h As IntPtr) As Boolean
    End Function

    ''' <summary>A square picture of the program's icon, or Nothing when there is none.</summary>
    Public Function Load(p As InstalledProgram, size As Integer) As Bitmap
        Try
            Dim file As String = UninstallCore.IconFile(p.DisplayIcon)
            If file <> "" AndAlso IO.File.Exists(file) Then
                Dim ext As String = Path.GetExtension(file).ToLowerInvariant()
                If ext = ".png" OrElse ext = ".jpg" OrElse ext = ".jpeg" OrElse ext = ".bmp" Then
                    Using img = Image.FromFile(file)
                        Return Fit(img, size)
                    End Using
                End If
                Dim b = FromFile(file, UninstallCore.IconIndex(p.DisplayIcon), size)
                If b IsNot Nothing Then Return b
            End If
            ' no usable icon: the first .exe in the install folder with the program's name, else any
            If p.Kind = ProgramKind.Program AndAlso p.InstallLocation <> "" AndAlso Not UninstallCore.IsSharedFolder(p.InstallLocation) AndAlso Directory.Exists(p.InstallLocation) Then
                Dim exes = Directory.GetFiles(p.InstallLocation, "*.exe").Where(Function(x) Not Path.GetFileName(x).StartsWith("unins", StringComparison.OrdinalIgnoreCase)).ToList()
                Dim key As String = New String(UninstallCore.CleanName(p.Name).Where(Function(c) Char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant()
                Dim best = exes.FirstOrDefault(Function(x) key.Length >= 3 AndAlso
                                                   New String(Path.GetFileNameWithoutExtension(x).Where(Function(c) Char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant().Contains(key.Substring(0, Math.Min(key.Length, 5))))
                If best Is Nothing Then best = exes.FirstOrDefault()
                If best IsNot Nothing Then Return FromFile(best, 0, size)
            End If
        Catch
        End Try
        Return Nothing
    End Function

    ''' <summary>The icon of a file (an .exe or .dll's first icon, or the picture of an .ico), or Nothing.</summary>
    Public Function LoadFile(file As String, size As Integer) As Bitmap
        Try
            If String.IsNullOrEmpty(file) OrElse Not IO.File.Exists(file) Then Return Nothing
            Dim b = FromFile(file, 0, size)
            If b IsNot Nothing Then Return b
            ' what Explorer shows for the file: its own icon, or Windows' standard one for its type
            Using ic = Icon.ExtractAssociatedIcon(file)
                If ic IsNot Nothing Then
                    Using bmp = ic.ToBitmap()
                        Return Fit(bmp, size)
                    End Using
                End If
            End Using
        Catch
        End Try
        Return Nothing
    End Function

    ''' <summary>
    ''' A startup entry's icon. Helpers such as Update.exe, updatechecker.exe or a service .exe often have no icon of
    ''' their own: then the icon of the program's main .exe next to it (or one folder down) is used, chosen by name.
    ''' </summary>
    Public Function LoadForStartup(exe As String, name As String, size As Integer) As Bitmap
        Try
            If String.IsNullOrEmpty(exe) OrElse Not IO.File.Exists(exe) Then Return Nothing
            Dim b = FromFile(exe, 0, size)
            If b IsNot Nothing Then Return b
            Dim key As String = Letters(name)
            Dim folder As String = Path.GetDirectoryName(exe)
            If key.Length >= 3 AndAlso Not UninstallCore.IsSharedFolder(folder) Then
                Dim opts As New EnumerationOptions With {.RecurseSubdirectories = True, .MaxRecursionDepth = 1, .IgnoreInaccessible = True}
                For Each f In Directory.EnumerateFiles(folder, "*.exe", opts).Take(200)
                    Dim n As String = Letters(Path.GetFileNameWithoutExtension(f))
                    If n.Length >= 3 AndAlso (key.StartsWith(n) OrElse n.StartsWith(key) OrElse n.Contains(key)) Then
                        b = FromFile(f, 0, size)
                        If b IsNot Nothing Then Return b
                    End If
                Next
            End If
        Catch
        End Try
        Return LoadFile(exe, size)
    End Function

    Private Function Letters(s As String) As String
        Return New String(If(s, "").Where(Function(c) Char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant()
    End Function

    Private Function FromFile(file As String, index As Integer, size As Integer) As Bitmap
        Dim h As IntPtr = IntPtr.Zero
        Dim id As Integer
        Try
            Dim got As Integer = PrivateExtractIcons(file, index, size, size, h, id, 1, 0)
            If (got <= 0 OrElse h = IntPtr.Zero) AndAlso size <> 32 Then
                h = IntPtr.Zero
                got = PrivateExtractIcons(file, index, 32, 32, h, id, 1, 0)
            End If
            If got > 0 AndAlso h <> IntPtr.Zero Then
                Using ic = Icon.FromHandle(h)
                    Using bmp = ic.ToBitmap()
                        Return Fit(bmp, size)
                    End Using
                End Using
            End If
        Catch
        Finally
            If h <> IntPtr.Zero Then DestroyIcon(h)
        End Try
        Return Nothing
    End Function

    Private Function Fit(img As Image, size As Integer) As Bitmap
        Dim b As New Bitmap(size, size)
        Using g = Graphics.FromImage(b)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            g.PixelOffsetMode = PixelOffsetMode.HighQuality
            Dim scale As Single = Math.Min(size / CSng(img.Width), size / CSng(img.Height))
            Dim w As Single = img.Width * scale, hh As Single = img.Height * scale
            g.DrawImage(img, (size - w) / 2, (size - hh) / 2, w, hh)
        End Using
        Return b
    End Function

    ''' <summary>A plain stand-in icon (a window shape) in the theme's colours, for programs without one.</summary>
    Public Function Placeholder(size As Integer, Optional glyph As String = Nothing) As Bitmap
        Dim b As New Bitmap(size, size)
        Using g = Graphics.FromImage(b)
            ' DrawString with grey anti-aliasing: ClearType text on a transparent picture gets dark edges
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAlias
            Using f As New Font(UiTheme.IconFont(10).FontFamily, size * 0.62F, FontStyle.Regular, GraphicsUnit.Pixel),
                  br As New SolidBrush(UiTheme.SubText),
                  sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}
                g.DrawString(If(glyph, ChrW(&HE737)), f, br, New RectangleF(0, 0, size, size), sf)
            End Using
        End Using
        Return b
    End Function
End Module
