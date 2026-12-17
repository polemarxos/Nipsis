Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.Json
Imports Microsoft.Win32.SafeHandles

''' <summary>Health of one physical drive. Values the drive does not report stay Nothing.</summary>
Public Class DriveHealth
    Public Property Number As Integer
    Public Property Model As String = ""
    ''' <summary>"SSD", "HDD" or "" when Windows does not know.</summary>
    Public Property Media As String = ""
    ''' <summary>"NVMe", "SATA", "USB"...</summary>
    Public Property Bus As String = ""
    Public Property SizeBytes As Long
    ''' <summary>"Healthy", "Warning", "Unhealthy" (Windows' own verdict).</summary>
    Public Property Health As String = ""
    Public Property TemperatureC As Integer?
    Public Property TemperatureMaxC As Integer?
    ''' <summary>How much of the rated life of an SSD is used, 0-100 (can go above 100).</summary>
    Public Property LifeUsedPercent As Integer?
    Public Property PowerOnHours As Long?
    Public Property BytesWritten As Long?
    Public Property BytesRead As Long?
    ''' <summary>NVMe: spare blocks left, percent.</summary>
    Public Property AvailableSpare As Integer?
    ''' <summary>Errors that were not corrected: uncorrected read/write errors, NVMe media errors, and reallocated,
    ''' pending or uncorrectable sectors. Errors the drive corrected by itself (normal) are not counted.</summary>
    Public Property Errors As Long?
    ''' <summary>Short English remarks (shown through Tr), e.g. the drive warning it is wearing out.</summary>
    Public Property Notes As New List(Of String)
    ''' <summary>Where the values came from, for the log ("Windows", "NVMe log", "SMART").</summary>
    Public Property Sources As New List(Of String)

    ''' <summary>How much of the rated life is left, 0-100.</summary>
    Public ReadOnly Property LifeLeftPercent As Integer?
        Get
            If Not LifeUsedPercent.HasValue Then Return Nothing
            Return Math.Clamp(100 - LifeUsedPercent.Value, 0, 100)
        End Get
    End Property
End Class

''' <summary>SMART attribute from an ATA drive: normalised value (100/200 = new, counts down) and raw counter.</summary>
Public Structure SmartAttribute
    Public Id As Integer
    Public Current As Integer
    Public Worst As Integer
    Public Raw As Long
End Structure

''' <summary>
''' Drive health from three sources: Windows' storage view (model, type, health, temperature, wear, hours, errors),
''' the NVMe health log of NVMe drives, and the SMART attributes of SATA drives (total data written, wear).
''' Only reads; nothing on the drives is changed.
''' </summary>
Public Module DriveHealthCore

    ' ---------- parsing (tested without hardware) ----------

    ''' <summary>Fills in values from an NVMe SMART / Health Information log page (512 bytes, NVMe spec log id 02h).</summary>
    Public Sub ApplyNvmeLog(d As DriveHealth, log As Byte())
        If log Is Nothing OrElse log.Length < 512 Then Return
        Dim warning As Integer = log(0)
        Dim kelvin As Integer = BitConverter.ToUInt16(log, 1)
        If kelvin > 200 AndAlso kelvin < 400 Then d.TemperatureC = kelvin - 273
        d.AvailableSpare = log(3)
        d.LifeUsedPercent = log(5)
        ' data units are 1000 sectors of 512 bytes; the lower 8 bytes of the 16-byte counters are plenty
        d.BytesRead = CLng(Math.Min(BitConverter.ToUInt64(log, 32), CULng(Long.MaxValue \ 512000))) * 512000
        d.BytesWritten = CLng(Math.Min(BitConverter.ToUInt64(log, 48), CULng(Long.MaxValue \ 512000))) * 512000
        d.PowerOnHours = CLng(Math.Min(BitConverter.ToUInt64(log, 128), CULng(Long.MaxValue)))
        Dim mediaErrors As Long = CLng(Math.Min(BitConverter.ToUInt64(log, 160), CULng(Long.MaxValue)))
        d.Errors = Math.Max(If(d.Errors, 0), mediaErrors)       ' Windows' error count may already hold these
        If (warning And &H1) <> 0 Then d.Notes.Add("Spare space is running low.")
        If (warning And &H2) <> 0 Then d.Notes.Add("The drive reports it is too hot.")
        If (warning And &H4) <> 0 Then d.Notes.Add("The drive reports its reliability is reduced.")
        If (warning And &H8) <> 0 Then d.Notes.Add("The drive has switched to read-only.")
        If d.LifeUsedPercent >= 90 Then d.Notes.Add("Nearly all of the rated life is used: back up and plan a replacement.")
    End Sub

    ''' <summary>Reads the 30 attribute slots of an ATA SMART data sector (512 bytes).</summary>
    Public Function ParseSmart(sector As Byte()) As Dictionary(Of Integer, SmartAttribute)
        Dim result As New Dictionary(Of Integer, SmartAttribute)
        If sector Is Nothing OrElse sector.Length < 362 Then Return result
        For i As Integer = 0 To 29
            Dim o As Integer = 2 + i * 12
            Dim id As Integer = sector(o)
            If id = 0 OrElse result.ContainsKey(id) Then Continue For
            Dim raw As Long = 0
            For b As Integer = 5 To 0 Step -1
                raw = (raw << 8) Or sector(o + 5 + b)
            Next
            result(id) = New SmartAttribute With {.Id = id, .Current = sector(o + 3), .Worst = sector(o + 4), .Raw = raw}
        Next
        Return result
    End Function

    ''' <summary>Fills in values from SATA SMART attributes. Units of the "written" counters differ per maker.</summary>
    Public Sub ApplySmart(d As DriveHealth, attrs As Dictionary(Of Integer, SmartAttribute))
        If attrs Is Nothing OrElse attrs.Count = 0 Then Return
        Dim a As SmartAttribute
        If attrs.TryGetValue(9, a) Then d.PowerOnHours = a.Raw And &HFFFFFFFFL
        ' temperature: 194, or 190 ("airflow temperature", what Samsung SATA SSDs report)
        For Each id In {194, 190}
            If attrs.TryGetValue(id, a) AndAlso (a.Raw And &HFF) > 0 AndAlso (a.Raw And &HFF) < 120 Then
                d.TemperatureC = CInt(a.Raw And &HFF)
                Exit For
            End If
        Next
        ' errors: replaced sectors (5), reads the drive could not correct (187, what Samsung Magician shows as
        ' "Uncorrectable Error Count"), sectors waiting for replacement (197) and unreadable sectors (198).
        ' 195 (ECC error rate) is not added: on Samsung drives it repeats the 187 count.
        Dim bad As Long = 0
        Dim any As Boolean = False
        For Each id In {5, 187, 197, 198}
            If attrs.TryGetValue(id, a) Then
                bad += a.Raw And &HFFFFFFFFL
                any = True
            End If
        Next
        If any Then d.Errors = bad
        If attrs.TryGetValue(187, a) AndAlso (a.Raw And &HFFFFFFFFL) > 0 Then
            d.Notes.Add(String.Format("NOTE187|{0}", a.Raw And &HFFFFFFFFL))
        End If
        If attrs.ContainsKey(5) AndAlso (attrs(5).Raw And &HFFFFFFFFL) > 0 Then d.Notes.Add("Some sectors were replaced by spares (reallocated).")
        If attrs.ContainsKey(197) AndAlso (attrs(197).Raw And &HFFFFFFFFL) > 0 Then d.Notes.Add("Some sectors could not be read and wait for replacement.")
        ' how much life is left: the first of these wear attributes the drive has (normalised 100 = new)
        If d.Media <> "HDD" Then
            For Each id In {231, 233, 177, 202, 169}
                If attrs.TryGetValue(id, a) AndAlso a.Current > 0 AndAlso a.Current <= 100 Then
                    d.LifeUsedPercent = 100 - a.Current
                    Exit For
                End If
            Next
        End If
        ' total written: 241 (and 246 on some Crucial/Micron drives), usually in 512-byte sectors
        Dim unit As Long = 512
        Dim model As String = d.Model.ToUpperInvariant()
        If model.Contains("INTEL") Then unit = 32L * 1024 * 1024                 ' Intel: 32 MiB units
        If model.Contains("KINGSTON") AndAlso model.Contains("SA400") Then unit = 1024L * 1024 * 1024  ' Kingston A400: GB
        If attrs.TryGetValue(241, a) AndAlso a.Raw > 0 Then
            d.BytesWritten = If(a.Raw > Long.MaxValue \ unit, Long.MaxValue, a.Raw * unit)
        ElseIf attrs.TryGetValue(246, a) AndAlso a.Raw > 0 Then
            d.BytesWritten = If(a.Raw > Long.MaxValue \ 512, Long.MaxValue, a.Raw * 512)
        End If
        If attrs.TryGetValue(242, a) AndAlso a.Raw > 0 Then d.BytesRead = If(a.Raw > Long.MaxValue \ unit, Long.MaxValue, a.Raw * unit)
    End Sub

    ' ---------- reading ----------

    Public Function LoadAll() As List(Of DriveHealth)
        Dim list As List(Of DriveHealth) = FromWindows()
        For Each d In list
            d.Sources.Add("Windows")
            Try
                If d.Bus.Equals("NVMe", StringComparison.OrdinalIgnoreCase) Then
                    Dim nvme = ReadNvmeLog(d.Number)
                    If nvme IsNot Nothing Then d.Sources.Add("NVMe log")
                    ApplyNvmeLog(d, nvme)
                ElseIf d.Bus.Equals("SATA", StringComparison.OrdinalIgnoreCase) OrElse d.Bus.Equals("ATA", StringComparison.OrdinalIgnoreCase) OrElse d.Bus.Equals("RAID", StringComparison.OrdinalIgnoreCase) Then
                    Dim smart = ParseSmart(ReadAtaSmart(d.Number))
                    If smart.Count = 0 Then smart = ParseSmart(ReadSmartLegacy(d.Number))
                    If smart.Count > 0 Then d.Sources.Add("SMART")
                    ApplySmart(d, smart)
                End If
            Catch ex As Exception
                Log.Write("Could not read the health data of disk " & d.Number, ex)
            End Try
            Log.Write("Drive " & d.Number & " " & d.Model & ": " & String.Join(", ", d.Sources) & "; errors " & If(d.Errors.HasValue, d.Errors.Value.ToString(), "-") &
                      "; life used " & If(d.LifeUsedPercent.HasValue, d.LifeUsedPercent.Value & "%", "-"))
            If d.Health = "Warning" Then d.Notes.Insert(0, "Windows reports a warning for this drive.")
            If d.Health = "Unhealthy" Then d.Notes.Insert(0, "Windows reports this drive as failing: back up your files now.")
            If d.TemperatureC.HasValue AndAlso d.TemperatureC.Value >= 70 Then d.Notes.Add("The drive is running hot.")
        Next
        Return list
    End Function

    ''' <summary>Windows' storage view (Get-PhysicalDisk and Get-StorageReliabilityCounter) as JSON from PowerShell.</summary>
    Private Function FromWindows() As List(Of DriveHealth)
        Dim script As String =
            "$ErrorActionPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" &
            "$l=@(Get-PhysicalDisk | ForEach-Object { $r = $_ | Get-StorageReliabilityCounter; " &
            "[pscustomobject]@{Number=[int]$_.DeviceId;Model=[string]$_.FriendlyName;Media=[string]$_.MediaType;Bus=[string]$_.BusType;" &
            "Size=[int64]$_.Size;Health=[string]$_.HealthStatus;Temp=$r.Temperature;TempMax=$r.TemperatureMax;Wear=$r.Wear;" &
            "Hours=$r.PowerOnHours;ReadErr=$r.ReadErrorsUncorrected;WriteErr=$r.WriteErrorsUncorrected} });" &
            "ConvertTo-Json -InputObject $l -Compress"
        Dim ps As String = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\v1.0\powershell.exe")
        Dim psi As New ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " &
                                        Convert.ToBase64String(Encoding.Unicode.GetBytes(script))) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardOutput = True, .StandardOutputEncoding = Encoding.UTF8}
        Dim json As String
        Using p = Process.Start(psi)
            json = p.StandardOutput.ReadToEnd()
            p.WaitForExit(60000)
        End Using
        Return ParseWindowsJson(json)
    End Function

    ''' <summary>Reads the PowerShell answer (tested with sample text).</summary>
    Public Function ParseWindowsJson(json As String) As List(Of DriveHealth)
        Dim l As New List(Of DriveHealth)
        If String.IsNullOrWhiteSpace(json) Then Return l
        Using doc = JsonDocument.Parse(json.Trim())
            Dim root = doc.RootElement
            Dim items As IEnumerable(Of JsonElement) = If(root.ValueKind = JsonValueKind.Array, root.EnumerateArray(), {root})
            For Each e In items
                Dim d As New DriveHealth With {
                    .Number = GetInt(e, "Number").GetValueOrDefault(), .Model = GetStr(e, "Model").Trim(), .Bus = GetStr(e, "Bus"),
                    .SizeBytes = GetLong(e, "Size").GetValueOrDefault(), .Health = GetStr(e, "Health")}
                Dim media As String = GetStr(e, "Media")
                d.Media = If(media = "SSD" OrElse media = "4", "SSD", If(media = "HDD" OrElse media = "3", "HDD", ""))
                Dim t = GetInt(e, "Temp")
                If t.HasValue AndAlso t.Value > 0 Then d.TemperatureC = t
                Dim tm = GetInt(e, "TempMax")
                If tm.HasValue AndAlso tm.Value > 0 Then d.TemperatureMaxC = tm
                Dim w = GetInt(e, "Wear")
                If w.HasValue AndAlso d.Media <> "HDD" Then d.LifeUsedPercent = w
                d.PowerOnHours = GetLong(e, "Hours")
                Dim re = GetLong(e, "ReadErr"), we = GetLong(e, "WriteErr")
                If re.HasValue OrElse we.HasValue Then d.Errors = re.GetValueOrDefault() + we.GetValueOrDefault()
                l.Add(d)
            Next
        End Using
        l.Sort(Function(a, b) a.Number.CompareTo(b.Number))
        Return l
    End Function

    Private Function GetStr(e As JsonElement, n As String) As String
        Dim v As JsonElement
        If e.TryGetProperty(n, v) Then
            If v.ValueKind = JsonValueKind.String Then Return v.GetString()
            If v.ValueKind = JsonValueKind.Number Then Return v.GetRawText()
        End If
        Return ""
    End Function

    Private Function GetLong(e As JsonElement, n As String) As Long?
        Dim v As JsonElement
        Dim x As Long
        If e.TryGetProperty(n, v) AndAlso v.ValueKind = JsonValueKind.Number AndAlso v.TryGetInt64(x) Then Return x
        Return Nothing
    End Function

    Private Function GetInt(e As JsonElement, n As String) As Integer?
        Dim l = GetLong(e, n)
        If l.HasValue AndAlso l.Value >= Integer.MinValue AndAlso l.Value <= Integer.MaxValue Then Return CInt(l.Value)
        Return Nothing
    End Function

    ' ---------- talking to the drives ----------

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function CreateFile(name As String, access As UInteger, share As UInteger, sec As IntPtr, disposition As UInteger, flags As UInteger, template As IntPtr) As SafeFileHandle
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Function DeviceIoControl(h As SafeFileHandle, code As UInteger, inBuf As Byte(), inSize As Integer, outBuf As Byte(), outSize As Integer, ByRef returned As Integer, overlapped As IntPtr) As Boolean
    End Function

    Private Const GENERIC_READ As UInteger = &H80000000UI
    Private Const GENERIC_WRITE As UInteger = &H40000000UI
    Private Const OPEN_EXISTING As UInteger = 3
    Private Const IOCTL_STORAGE_QUERY_PROPERTY As UInteger = &H2D1400UI
    Private Const IOCTL_ATA_PASS_THROUGH As UInteger = &H4D02CUI

    Private Function OpenDisk(n As Integer) As SafeFileHandle
        Dim h = CreateFile("\\.\PhysicalDrive" & n, GENERIC_READ Or GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero)
        If h.IsInvalid Then Throw New IOException("Cannot open disk " & n & " (error " & Marshal.GetLastWin32Error() & ")")
        Return h
    End Function

    ''' <summary>The NVMe SMART / Health log (log page 02h) through IOCTL_STORAGE_QUERY_PROPERTY.</summary>
    Private Function ReadNvmeLog(n As Integer) As Byte()
        If Not OperatingSystem.IsWindows() Then Return Nothing
        Const headerSize As Integer = 8 + 40          ' STORAGE_PROPERTY_QUERY head + STORAGE_PROTOCOL_SPECIFIC_DATA
        Dim buf(headerSize + 512 - 1) As Byte
        BitConverter.GetBytes(50).CopyTo(buf, 0)      ' StorageDeviceProtocolSpecificProperty
        BitConverter.GetBytes(0).CopyTo(buf, 4)       ' PropertyStandardQuery
        BitConverter.GetBytes(3).CopyTo(buf, 8)       ' ProtocolTypeNvme
        BitConverter.GetBytes(2).CopyTo(buf, 12)      ' NVMeDataTypeLogPage
        BitConverter.GetBytes(2).CopyTo(buf, 16)      ' NVME_LOG_PAGE_HEALTH_INFO
        BitConverter.GetBytes(0).CopyTo(buf, 20)
        BitConverter.GetBytes(40).CopyTo(buf, 24)     ' ProtocolDataOffset (after the 40-byte structure)
        BitConverter.GetBytes(512).CopyTo(buf, 28)    ' ProtocolDataLength
        Using h = OpenDisk(n)
            Dim got As Integer
            If Not DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, buf.Length, buf, buf.Length, got, IntPtr.Zero) Then Return Nothing
        End Using
        ' answer: STORAGE_PROTOCOL_DATA_DESCRIPTOR (Version, Size, then the protocol data header) + the log
        Dim offset As Integer = 8 + BitConverter.ToInt32(buf, 8 + 16)
        Dim length As Integer = BitConverter.ToInt32(buf, 8 + 20)
        If offset < 8 OrElse length < 512 OrElse offset + 512 > buf.Length Then Return Nothing
        Return buf.AsSpan(offset, 512).ToArray()
    End Function

    ''' <summary>
    ''' ATA SMART READ DATA through the older SMART_RCV_DRIVE_DATA call, which some controllers answer when they
    ''' refuse ATA pass-through.
    ''' </summary>
    Private Function ReadSmartLegacy(n As Integer) As Byte()
        If Not OperatingSystem.IsWindows() Then Return Nothing
        Const SMART_RCV_DRIVE_DATA As UInteger = &H7C088UI
        ' SENDCMDINPARAMS (packed): cBufferSize(4), IDEREGS(8), bDriveNumber(1), reserved(3), reserved(16), buffer(1)
        Dim input(32) As Byte
        BitConverter.GetBytes(512).CopyTo(input, 0)
        Dim regs As Byte() = {&HD0, 1, 1, &H4F, &HC2, CByte(&HA0 Or ((n And 1) << 4)), &HB0, 0}
        regs.CopyTo(input, 4)
        input(12) = CByte(n And &HFF)
        ' SENDCMDOUTPARAMS: cBufferSize(4), DRIVERSTATUS(12), then the 512-byte sector
        Dim output(16 + 512 - 1) As Byte
        Using h = OpenDisk(n)
            Dim got As Integer
            If Not DeviceIoControl(h, SMART_RCV_DRIVE_DATA, input, input.Length, output, output.Length, got, IntPtr.Zero) Then Return Nothing
            If got < 16 + 362 Then Return Nothing
        End Using
        Return output.AsSpan(16, 512).ToArray()
    End Function

    ''' <summary>ATA SMART READ DATA through IOCTL_ATA_PASS_THROUGH (64-bit layout of ATA_PASS_THROUGH_EX).</summary>
    Private Function ReadAtaSmart(n As Integer) As Byte()
        If Not OperatingSystem.IsWindows() Then Return Nothing
        Const headerSize As Integer = 48
        Dim buf(headerSize + 512 - 1) As Byte
        BitConverter.GetBytes(CUShort(headerSize)).CopyTo(buf, 0)   ' Length
        BitConverter.GetBytes(CUShort(&H3)).CopyTo(buf, 2)          ' ATA_FLAGS_DRDY_REQUIRED | ATA_FLAGS_DATA_IN
        BitConverter.GetBytes(512).CopyTo(buf, 8)                   ' DataTransferLength
        BitConverter.GetBytes(10).CopyTo(buf, 12)                   ' TimeOutValue (s)
        BitConverter.GetBytes(CLng(headerSize)).CopyTo(buf, 24)     ' DataBufferOffset
        ' CurrentTaskFile at 40: features D0 (READ DATA), count 1, LBA 1, 4F, C2, device A0, command B0 (SMART)
        Dim tf As Byte() = {&HD0, 1, 1, &H4F, &HC2, &HA0, &HB0, 0}
        tf.CopyTo(buf, 40)
        Using h = OpenDisk(n)
            Dim got As Integer
            If Not DeviceIoControl(h, IOCTL_ATA_PASS_THROUGH, buf, buf.Length, buf, buf.Length, got, IntPtr.Zero) Then Return Nothing
        End Using
        Return buf.AsSpan(headerSize, 512).ToArray()
    End Function
End Module
