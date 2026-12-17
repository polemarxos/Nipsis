Imports System.Collections.Generic
Imports System.IO
Imports System.Text

''' <summary>What a .lnk file points to (read straight from the file, no COM needed).</summary>
Public Class LnkInfo
    Public Property TargetPath As String = ""
    Public Property Arguments As String = ""
    Public Property WorkingDir As String = ""
    ''' <summary>2 removable, 3 fixed, 4 network, 5 CD/DVD, 6 RAM disk; 0 = unknown.</summary>
    Public Property DriveType As Integer
    Public Property IsNetwork As Boolean
    ''' <summary>An "advertised" Windows Installer shortcut: it points to the installer, not to a file.</summary>
    Public Property IsAdvertised As Boolean
    ''' <summary>The path relative to the shortcut's own folder (stored in Unicode), when the shortcut has one.</summary>
    Public Property RelativePath As String = ""
    ''' <summary>
    ''' True when the target path came only from the shortcut's ANSI text and holds non-English letters. Its exact
    ''' spelling then depends on the code page of the PC that made the shortcut, so it is not fully certain.
    ''' </summary>
    Public Property TargetFromAnsi As Boolean
End Class

Public Class BrokenShortcut
    Public Property LinkPath As String
    Public Property TargetPath As String
    ''' <summary>"Desktop", "Start menu", "Quick Launch" (English, shown through Tr).</summary>
    Public Property Location As String
End Class

''' <summary>Finds shortcuts whose program or file no longer exists.</summary>
Public Module ShortcutsCore

    Private Const HasLinkTargetIDList As UInteger = &H1UI
    Private Const HasLinkInfo As UInteger = &H2UI
    Private Const HasName As UInteger = &H4UI
    Private Const HasRelativePath As UInteger = &H8UI
    Private Const HasWorkingDir As UInteger = &H10UI
    Private Const HasArguments As UInteger = &H20UI
    Private Const HasIconLocation As UInteger = &H40UI
    Private Const IsUnicode As UInteger = &H80UI
    Private Const HasDarwinID As UInteger = &H1000UI

    ''' <summary>Reads a Shell Link (.lnk) file (MS-SHLLINK). Returns Nothing when it is not a valid shortcut.</summary>
    Public Function ReadLnk(data As Byte()) As LnkInfo
        Try
            If data Is Nothing OrElse data.Length < 76 OrElse BitConverter.ToUInt32(data, 0) <> &H4CUI Then Return Nothing
            Dim flags As UInteger = BitConverter.ToUInt32(data, &H14)
            Dim info As New LnkInfo With {.IsAdvertised = (flags And HasDarwinID) <> 0}
            Dim pos As Integer = 76
            If (flags And HasLinkTargetIDList) <> 0 Then
                pos += 2 + BitConverter.ToUInt16(data, pos)
            End If
            If (flags And HasLinkInfo) <> 0 Then
                Dim start As Integer = pos
                Dim size As Integer = CInt(BitConverter.ToUInt32(data, start))
                Dim headerSize As Integer = CInt(BitConverter.ToUInt32(data, start + 4))
                Dim liFlags As UInteger = BitConverter.ToUInt32(data, start + 8)
                Dim volOff As Integer = CInt(BitConverter.ToUInt32(data, start + 12))
                Dim localOff As Integer = CInt(BitConverter.ToUInt32(data, start + 16))
                Dim suffixOff As Integer = CInt(BitConverter.ToUInt32(data, start + 24))
                Dim localPath As String = ""
                Dim suffix As String = ""
                If headerSize >= &H24 Then
                    Dim localU As Integer = CInt(BitConverter.ToUInt32(data, start + 28))
                    Dim suffixU As Integer = CInt(BitConverter.ToUInt32(data, start + 32))
                    If localU > 0 Then localPath = ReadZString(data, start + localU, True)
                    If suffixU > 0 Then suffix = ReadZString(data, start + suffixU, True)
                End If
                If (liFlags And 1UI) <> 0 Then
                    If localPath = "" Then
                        localPath = ReadZString(data, start + localOff, False)
                        If HasHighBytes(data, start + localOff) Then info.TargetFromAnsi = True
                    End If
                    If volOff > 0 Then info.DriveType = CInt(BitConverter.ToUInt32(data, start + volOff + 4))
                End If
                If (liFlags And 2UI) <> 0 Then info.IsNetwork = True
                If suffix = "" AndAlso suffixOff > 0 Then
                    suffix = ReadZString(data, start + suffixOff, False)
                    If HasHighBytes(data, start + suffixOff) Then info.TargetFromAnsi = True
                End If
                info.TargetPath = localPath & suffix
                pos = start + size
            End If
            Dim uni As Boolean = (flags And IsUnicode) <> 0
            If (flags And HasName) <> 0 Then ReadCounted(data, pos, uni)
            Dim relative As String = ""
            If (flags And HasRelativePath) <> 0 Then relative = ReadCounted(data, pos, uni)
            info.RelativePath = relative
            If (flags And HasWorkingDir) <> 0 Then info.WorkingDir = ReadCounted(data, pos, uni)
            If (flags And HasArguments) <> 0 Then info.Arguments = ReadCounted(data, pos, uni)
            If (flags And HasIconLocation) <> 0 Then ReadCounted(data, pos, uni)

            ' extra data: an EnvironmentVariableDataBlock holds targets like "%ProgramFiles%\App\app.exe"
            While pos + 8 <= data.Length
                Dim blockSize As Integer = CInt(BitConverter.ToUInt32(data, pos))
                If blockSize < 8 OrElse pos + blockSize > data.Length Then Exit While
                Dim sig As UInteger = BitConverter.ToUInt32(data, pos + 4)
                If sig = &HA0000001UI AndAlso blockSize >= &H314 AndAlso info.TargetPath = "" Then
                    Dim envTarget As String = ReadZString(data, pos + 8 + 260, True)
                    If envTarget = "" Then
                        envTarget = ReadZString(data, pos + 8, False)
                        If HasHighBytes(data, pos + 8) Then info.TargetFromAnsi = True
                    End If
                    info.TargetPath = envTarget
                End If
                pos += blockSize
            End While

            If info.TargetPath = "" AndAlso relative <> "" Then info.TargetPath = relative
            Return info
        Catch
            Return Nothing
        End Try
    End Function

    Private Function ReadZString(data As Byte(), offset As Integer, unicode As Boolean) As String
        If offset <= 0 OrElse offset >= data.Length Then Return ""
        Dim i As Integer = offset
        If unicode Then
            While i + 1 < data.Length AndAlso (data(i) <> 0 OrElse data(i + 1) <> 0)
                i += 2
            End While
            Return Encoding.Unicode.GetString(data, offset, i - offset)
        End If
        While i < data.Length AndAlso data(i) <> 0
            i += 1
        End While
        Return Ansi.GetString(data, offset, i - offset)
    End Function

    ''' <summary>True when the bytes hold letters outside plain English (A-Z), whose meaning depends on the code page.</summary>
    Private Function HasHighBytes(data As Byte(), offset As Integer) As Boolean
        Dim i As Integer = offset
        While i > 0 AndAlso i < data.Length AndAlso data(i) <> 0
            If data(i) >= 128 Then Return True
            i += 1
        End While
        Return False
    End Function

    <System.Runtime.InteropServices.DllImport("kernel32.dll")>
    Private Function GetACP() As Integer
    End Function

    ''' <summary>Windows' "ANSI" code page (1253 on Greek Windows); the tests can set it.</summary>
    Public Property AnsiCodePage As Integer = 0

    Private _ansi As Encoding
    Private _ansiPage As Integer = -1

    ''' <summary>
    ''' The encoding Windows used for the shortcut's ANSI text. Reading it as Latin-1 turned Greek folder names
    ''' into "ÐÑÏÃÑÁÌÌÁÔÁ" and made good shortcuts look broken.
    ''' </summary>
    Private ReadOnly Property Ansi As Encoding
        Get
            Dim page As Integer = AnsiCodePage
            If page = 0 Then
                Try
                    If OperatingSystem.IsWindows() Then page = GetACP()
                Catch
                End Try
            End If
            If page = 0 Then page = 1252
            If _ansi Is Nothing OrElse page <> _ansiPage Then
                Try
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
                    _ansi = Encoding.GetEncoding(page)
                Catch
                    _ansi = Encoding.Latin1
                End Try
                _ansiPage = page
            End If
            Return _ansi
        End Get
    End Property

    Private Function ReadCounted(data As Byte(), ByRef pos As Integer, unicode As Boolean) As String
        Dim count As Integer = BitConverter.ToUInt16(data, pos)
        pos += 2
        Dim bytes As Integer = If(unicode, count * 2, count)
        Dim s As String = If(unicode, Encoding.Unicode.GetString(data, pos, bytes), Ansi.GetString(data, pos, bytes))
        pos += bytes
        Return s
    End Function

    ''' <summary>
    ''' True only when the target surely does not exist: on a local fixed drive that is present.
    ''' Network, removable and CD targets, shell items (Control Panel...) and installer shortcuts are never reported.
    ''' </summary>
    Public Function IsBroken(info As LnkInfo, Optional linkPath As String = "") As Boolean
        If info Is Nothing OrElse info.IsAdvertised OrElse info.IsNetwork Then Return False
        If info.DriveType = 2 OrElse info.DriveType = 4 OrElse info.DriveType = 5 Then Return False
        Dim target As String = Environment.ExpandEnvironmentVariables(info.TargetPath).Trim()
        If target = "" OrElse target.Contains("%"c) OrElse target.StartsWith("\\") Then Return False
        ' "?" = a letter the code page could not show: the real name is unknown, so don't guess
        If target.Contains("?"c) OrElse target.Contains(ChrW(&HFFFD)) Then Return False
        If Not Path.IsPathRooted(target) Then Return False
        Try
            Dim root As String = Path.GetPathRoot(target)
            If String.IsNullOrEmpty(root) OrElse Not Directory.Exists(root) Then Return False   ' drive not connected
            If File.Exists(target) OrElse Directory.Exists(target) Then Return False
            ' the relative path is stored in Unicode: if it leads to the file, the shortcut works
            If info.RelativePath <> "" AndAlso linkPath <> "" Then
                Dim rel As String = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(linkPath), info.RelativePath))
                If File.Exists(rel) OrElse Directory.Exists(rel) Then Return False
            End If
            Return True
        Catch
            Return False
        End Try
    End Function

    ''' <summary>The folders searched for shortcuts, with an English location name.</summary>
    Public Function SearchFolders() As List(Of KeyValuePair(Of String, String))
        Dim l As New List(Of KeyValuePair(Of String, String))
        Dim add = Sub(folder As String, name As String)
                      If Not String.IsNullOrEmpty(folder) AndAlso Directory.Exists(folder) Then l.Add(New KeyValuePair(Of String, String)(folder, name))
                  End Sub
        add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop")
        add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Desktop")
        add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Start menu")
        add(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Start menu")
        add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft\Internet Explorer\Quick Launch"), "Quick Launch")
        Return l
    End Function

    Public Function FindBroken(folders As List(Of KeyValuePair(Of String, String))) As List(Of BrokenShortcut)
        Dim result As New List(Of BrokenShortcut)
        Dim opts As New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True,
                                                 .AttributesToSkip = FileAttributes.ReparsePoint}
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each kv In folders
            Try
                For Each f In Directory.EnumerateFiles(kv.Key, "*.lnk", opts)
                    If Not seen.Add(f) Then Continue For
                    Dim info As LnkInfo = Nothing
                    Try
                        Dim fi As New FileInfo(f)
                        If fi.Length > 1024 * 1024 Then Continue For
                        info = ReadLnk(File.ReadAllBytes(f))
                    Catch
                    End Try
                    If IsBroken(info, f) Then
                        result.Add(New BrokenShortcut With {.LinkPath = f, .TargetPath = info.TargetPath, .Location = kv.Value})
                    End If
                Next
            Catch
            End Try
        Next
        Return result
    End Function
End Module
