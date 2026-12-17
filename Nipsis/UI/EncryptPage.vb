Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

''' <summary>File Encrypter / Decrypter: AES-256 with a password.</summary>
Public Class EncryptPage
    Inherits ToolPage

    Private ReadOnly _list As ListView
    Private ReadOnly _pass As New TextBox With {.UseSystemPasswordChar = True, .Width = 220}
    Private ReadOnly _pass2 As New TextBox With {.UseSystemPasswordChar = True, .Width = 220}
    Private ReadOnly _show As New CheckBox With {.AutoSize = True}
    Private ReadOnly _shredOriginal As New CheckBox With {.AutoSize = True}
    Private ReadOnly _strength As Label
    Private ReadOnly _encrypt As FlatButton
    Private ReadOnly _decrypt As FlatButton

    Public Sub New()
        MyBase.New(Lang.Tr("File Encrypter"), Lang.Tr("Locks files with a password (AES-256). Without the password nobody can open them, not even Nipsis, so keep the password safe. Drag files here."), ChrW(&HE72E))
        AddButton(Lang.Tr("Add files"), ButtonKind.Neutral, ChrW(&HE710), AddressOf AddFiles)
        AddButton(Lang.Tr("Remove from list"), ButtonKind.Neutral, ChrW(&HE711), Sub()
                                                                                 For Each it In _list.SelectedItems.Cast(Of ListViewItem)().ToList()
                                                                                     _list.Items.Remove(it)
                                                                                 Next
                                                                                 UpdateState()
                                                                             End Sub)
        _encrypt = AddButton(Lang.Tr("Encrypt"), ButtonKind.Primary, ChrW(&HE72E), AddressOf EncryptAll)
        _decrypt = AddButton(Lang.Tr("Decrypt"), ButtonKind.Neutral, ChrW(&HE785), AddressOf DecryptAll)
        AddSelectButtons(Function() _list)

        _list = MakeList("Name|280", "Size|110|r", "State|130", "Location|420")
        _list.MultiSelect = True

        ' password box under the list
        Dim panel As New TableLayoutPanel With {.Dock = DockStyle.Bottom, .AutoSize = True, .ColumnCount = 4, .Padding = New Padding(0, 12, 0, 0),
                                                .BackColor = Color.Transparent}
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Dim l1 = UiTheme.MakeLabel(Lang.Tr("Password:"))
        Dim l2 = UiTheme.MakeLabel(Lang.Tr("Repeat password:"))
        l1.Margin = New Padding(0, 6, 8, 0)
        l2.Margin = New Padding(0, 6, 8, 0)
        _strength = UiTheme.MakeLabel("", True)
        _strength.Margin = New Padding(8, 6, 0, 0)
        _show.Text = Lang.Tr("Show")
        _shredOriginal.Text = Lang.Tr("Shred the originals after encrypting")
        panel.Controls.Add(l1, 0, 0)
        panel.Controls.Add(_pass, 1, 0)
        panel.Controls.Add(_show, 2, 0)
        panel.Controls.Add(_strength, 3, 0)
        panel.Controls.Add(l2, 0, 1)
        panel.Controls.Add(_pass2, 1, 1)
        panel.Controls.Add(_shredOriginal, 1, 2)
        panel.SetColumnSpan(_shredOriginal, 3)
        AddHandler _show.CheckedChanged, Sub()
                                             _pass.UseSystemPasswordChar = Not _show.Checked
                                             _pass2.UseSystemPasswordChar = Not _show.Checked
                                         End Sub
        AddHandler _pass.TextChanged, Sub() ShowStrength()
        DisableWhileBusy(_pass, _pass2, _shredOriginal)

        Body.Controls.Add(Framed(_list))
        Body.Controls.Add(panel)
        FileDrop.Enable(_list, AddressOf AddPaths)
        UpdateState()
    End Sub

    Private Sub ShowStrength()
        Dim p As String = _pass.Text
        If p = "" Then
            _strength.Text = ""
            Return
        End If
        Dim kinds As Integer = 0
        If p.Any(AddressOf Char.IsLower) Then kinds += 1
        If p.Any(AddressOf Char.IsUpper) Then kinds += 1
        If p.Any(AddressOf Char.IsDigit) Then kinds += 1
        If p.Any(Function(c) Not Char.IsLetterOrDigit(c)) Then kinds += 1
        If p.Length >= 16 OrElse (p.Length >= 12 AndAlso kinds >= 3) Then
            _strength.Text = Lang.Tr("Strong password")
            _strength.ForeColor = UiTheme.Good
        ElseIf p.Length >= 10 AndAlso kinds >= 2 Then
            _strength.Text = Lang.Tr("Medium password: longer is better")
            _strength.ForeColor = UiTheme.Warn
        Else
            _strength.Text = Lang.Tr("Weak password: use at least 12 characters")
            _strength.ForeColor = UiTheme.Danger
        End If
    End Sub

    Private Sub UpdateState()
        Dim files = Paths()
        _encrypt.Enabled = files.Any(Function(f) Not EncryptCore.IsEncryptedFile(f)) AndAlso Not IsBusy
        _decrypt.Enabled = files.Any(Function(f) EncryptCore.IsEncryptedFile(f)) AndAlso Not IsBusy
        If files.Count = 0 Then SetStatus(Lang.Tr("Add files to encrypt, or encrypted .nipsis files to open."))
    End Sub

    ''' <summary>The files to work on: the selected rows, or every row when none is selected.</summary>
    Private Function Targets() As List(Of String)
        Dim sel = _list.SelectedItems.Cast(Of ListViewItem)().Where(Function(i) i IsNot Nothing).Select(Function(i) CStr(i.Tag)).ToList()
        Return If(sel.Count > 0, sel, Paths())
    End Function

    Private Function Paths() As List(Of String)
        Return _list.Items.Cast(Of ListViewItem)().Select(Function(i) CStr(i.Tag)).ToList()
    End Function

    Private Sub AddFiles()
        Using d As New OpenFileDialog With {.Multiselect = True, .Title = Lang.Tr("Files to encrypt or decrypt")}
            If d.ShowDialog(FindForm()) = DialogResult.OK Then AddPaths(d.FileNames.ToList())
        End Using
    End Sub

    Private Sub AddPaths(paths As List(Of String))
        Dim existing = New HashSet(Of String)(Me.Paths(), StringComparer.OrdinalIgnoreCase)
        Dim all As New List(Of String)
        For Each p In paths
            If Directory.Exists(p) Then
                Try
                    all.AddRange(Directory.GetFiles(p, "*", SearchOption.AllDirectories))
                Catch
                End Try
            ElseIf File.Exists(p) Then
                all.Add(p)
            End If
        Next
        For Each f In all
            If Not existing.Add(f) Then Continue For
            AddRow(f)
        Next
        UpdateState()
        If _list.Items.Count > 0 Then SetStatus(Lang.Tr("{0} file(s) in the list.", _list.Items.Count))
    End Sub

    Private Sub AddRow(f As String)
        Dim it As New ListViewItem(Path.GetFileName(f)) With {.Tag = f}
        it.SubItems.Add(Fmt.Bytes(New FileInfo(f).Length))
        it.SubItems.Add(If(EncryptCore.IsEncryptedFile(f), Lang.Tr("Encrypted"), Lang.Tr("Not encrypted")))
        it.SubItems.Add(Path.GetDirectoryName(f))
        _list.Items.Add(it)
    End Sub

    Private Async Sub EncryptAll()
        Dim files = Targets().Where(Function(f) Not EncryptCore.IsEncryptedFile(f)).ToList()
        If files.Count = 0 Then Return
        If _pass.Text.Length < 8 Then
            MessageBox.Show(FindForm(), Lang.Tr("Use a password of at least 8 characters."), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        If _pass.Text <> _pass2.Text Then
            MessageBox.Show(FindForm(), Lang.Tr("The two passwords are not the same."), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim shred As Boolean = _shredOriginal.Checked
        Dim msg As String = Lang.Tr("Encrypt {0} file(s)? If you forget the password, they cannot be opened again.", files.Count)
        If shred Then msg &= Environment.NewLine & Lang.Tr("The original files will be shredded afterwards.")
        If Not Confirm(msg, shred) Then Return
        Dim password As String = _pass.Text
        Dim made As New List(Of String)
        Dim notShredded As New List(Of String)
        Dim ok = Await RunAsync(Sub(ct)
                                    Dim n As Integer = 0
                                    For Each f In files
                                        n += 1
                                        SetStatus(Lang.Tr("Encrypting {0} ({1} of {2})...", Path.GetFileName(f), n, files.Count))
                                        Dim dest As String = EncryptCore.UniquePath(f & EncryptCore.Extension)
                                        EncryptCore.EncryptFile(f, dest, password, Sub(pc) SetProgress(pc), ct)
                                        made.Add(dest)
                                        If shred Then
                                            Dim sr = ShredderCore.ShredPaths({f}, CType(AppSettings.Current.ShredMethod, ShredMethod))
                                            notShredded.AddRange(sr.Failed)
                                        End If
                                    Next
                                End Sub, Lang.Tr("Encrypting..."))
        Refresh(made)
        If ok Then
            Log.Write("Encrypted " & made.Count & " file(s)")
            If notShredded.Count = 0 Then
                Dim done As String = Lang.Tr("{0} file(s) encrypted (.nipsis).", made.Count)
                If Not shred Then done &= " " & Lang.Tr("The original files were kept; tick ""Shred the originals"" to remove them.")
                SetStatus(done, UiTheme.Good)
            Else
                SetStatus(Lang.Tr("{0} file(s) encrypted, but these originals could not be shredded (in use?): {1}", made.Count,
                                  String.Join(", ", notShredded.Select(Function(x) IO.Path.GetFileName(x)))), UiTheme.Warn)
            End If
            _pass.Clear()
            _pass2.Clear()
        End If
    End Sub

    Private Async Sub DecryptAll()
        Dim files = Targets().Where(Function(f) EncryptCore.IsEncryptedFile(f)).ToList()
        If files.Count = 0 Then Return
        If _pass.Text = "" Then
            MessageBox.Show(FindForm(), Lang.Tr("Enter the password."), "Nipsis", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim password As String = _pass.Text
        Dim made As New List(Of String)
        Dim wrong As New List(Of String)
        Dim ok = Await RunAsync(Sub(ct)
                                    Dim n As Integer = 0
                                    For Each f In files
                                        n += 1
                                        SetStatus(Lang.Tr("Decrypting {0} ({1} of {2})...", Path.GetFileName(f), n, files.Count))
                                        Try
                                            made.Add(EncryptCore.DecryptFile(f, Path.GetDirectoryName(f), password, Sub(pc) SetProgress(pc), ct))
                                        Catch ex As EncryptCore.WrongPasswordException
                                            wrong.Add(Path.GetFileName(f))
                                        End Try
                                    Next
                                End Sub, Lang.Tr("Decrypting..."))
        Refresh(made)
        If ok Then
            If wrong.Count = 0 Then
                SetStatus(Lang.Tr("{0} file(s) decrypted. The encrypted copies were kept.", made.Count), UiTheme.Good)
                _pass.Clear()
                _pass2.Clear()
            Else
                SetStatus(Lang.Tr("Wrong password for: {0}", String.Join(", ", wrong)), UiTheme.Danger)
            End If
        End If
    End Sub

    ''' <summary>Updates the list: gone files out, new files in.</summary>
    Private Overloads Sub Refresh(added As List(Of String))
        For Each it In _list.Items.Cast(Of ListViewItem)().ToList()
            If Not File.Exists(CStr(it.Tag)) Then
                _list.Items.Remove(it)
            Else
                it.SubItems(2).Text = If(EncryptCore.IsEncryptedFile(CStr(it.Tag)), Lang.Tr("Encrypted"), Lang.Tr("Not encrypted"))
            End If
        Next
        Dim existing = New HashSet(Of String)(Paths(), StringComparer.OrdinalIgnoreCase)
        For Each f In added
            If File.Exists(f) AndAlso existing.Add(f) Then AddRow(f)
        Next
        UpdateState()
    End Sub
End Class
