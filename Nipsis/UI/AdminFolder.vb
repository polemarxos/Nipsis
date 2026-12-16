Imports System.IO
Imports System.Security.AccessControl
Imports System.Security.Principal

''' <summary>
''' %ProgramData%\Nipsis, writable only by administrators and SYSTEM. Downloaded updates are kept there, so a normal
''' program cannot swap the installer after its checksum was checked.
''' </summary>
Public Module AdminFolder

    Public Function Ensure() As String
        Dim dir As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nipsis")
        Dim di As DirectoryInfo = Directory.CreateDirectory(dir)
        Try
            Dim sec As New DirectorySecurity()
            sec.SetAccessRuleProtection(True, False)        ' no inherited rights from ProgramData (where users may write)
            Dim inherit = InheritanceFlags.ContainerInherit Or InheritanceFlags.ObjectInherit
            sec.AddAccessRule(New FileSystemAccessRule(New SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, Nothing),
                              FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow))
            sec.AddAccessRule(New FileSystemAccessRule(New SecurityIdentifier(WellKnownSidType.LocalSystemSid, Nothing),
                              FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow))
            sec.SetOwner(New SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, Nothing))
            di.SetAccessControl(sec)
        Catch ex As Exception
            Log.Write("Could not protect " & dir, ex)
        End Try
        Return dir
    End Function
End Module
