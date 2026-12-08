Imports System.Diagnostics
Imports System.Linq
Imports System.Text.RegularExpressions

Public Module ModTunnel

    Public Const DefaultRelay As String = "bore.pub"
    Private ReadOnly BoreDownloadUrls As String() = {
        "https://downloads.sourceforge.net/project/bore.mirror/v0.5.2/bore-v0.5.2-x86_64-pc-windows-msvc.zip",
        "https://github.com/ekzhang/bore/releases/download/v0.5.2/bore-v0.5.2-x86_64-pc-windows-msvc.zip",
        "https://ghproxy.net/https://github.com/ekzhang/bore/releases/download/v0.5.2/bore-v0.5.2-x86_64-pc-windows-msvc.zip",
        "https://gh-proxy.com/https://github.com/ekzhang/bore/releases/download/v0.5.2/bore-v0.5.2-x86_64-pc-windows-msvc.zip"
    }

    Private ReadOnly TunnelLock As New Object()
    Private TunnelProcess As Process
    Private TunnelAddressValue As String
    Private TunnelPortValue As Integer
    Private TunnelRelayValue As String

    Public Event TunnelReady(Address As String)
    Public Event TunnelStopped()

    Public ReadOnly Property IsTunnelRunning As Boolean
        Get
            SyncLock TunnelLock
                Return TunnelProcess IsNot Nothing AndAlso Not TunnelProcess.HasExited
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property TunnelAddress As String
        Get
            SyncLock TunnelLock
                Return TunnelAddressValue
            End SyncLock
        End Get
    End Property

    Public ReadOnly Property TunnelPort As Integer
        Get
            SyncLock TunnelLock
                Return TunnelPortValue
            End SyncLock
        End Get
    End Property

    Public Function GetBorePath() As String
        Return Paths.Base & "PCL\Tools\bore.exe"
    End Function

    Public Sub StartTunnel(LocalPort As Integer, Optional Relay As String = "", Optional ShowHint As Boolean = True)
        If LocalPort < 1 OrElse LocalPort > 65535 Then
            If ShowHint Then Hint("端口号必须在 1 到 65535 之间。", HintType.Red)
            Return
        End If
        Relay = If(String.IsNullOrWhiteSpace(Relay), DefaultRelay, Relay.Trim())
        RunInThread(
        Sub()
            Try
                StopTunnel()
                EnsureBore()
                Dim StartInfo As New ProcessStartInfo With {
                    .FileName = GetBorePath(),
                    .Arguments = $"local {LocalPort} --to ""{Relay}""",
                    .UseShellExecute = False,
                    .CreateNoWindow = True,
                    .RedirectStandardOutput = True,
                    .RedirectStandardError = True,
                    .StandardOutputEncoding = Encoding.UTF8,
                    .StandardErrorEncoding = Encoding.UTF8
                }
                Dim ProcessObject As New Process With {.StartInfo = StartInfo, .EnableRaisingEvents = True}
                AddHandler ProcessObject.OutputDataReceived,
                    Sub(sender, e) HandleTunnelLine(e.Data)
                AddHandler ProcessObject.ErrorDataReceived,
                    Sub(sender, e) HandleTunnelError(e.Data)
                SyncLock TunnelLock
                    TunnelProcess = ProcessObject
                    TunnelAddressValue = ""
                    TunnelPortValue = LocalPort
                    TunnelRelayValue = Relay
                End SyncLock
                ProcessObject.Start()
                ProcessObject.BeginOutputReadLine()
                ProcessObject.BeginErrorReadLine()
                If ShowHint Then Hint($"正在通过 {Relay} 建立内网穿透……", HintType.Blue)
                ProcessObject.WaitForExit()
                Dim ExitCode = ProcessObject.ExitCode
                Dim WasCurrent As Boolean
                SyncLock TunnelLock
                    WasCurrent = TunnelProcess Is ProcessObject
                    If WasCurrent Then TunnelProcess = Nothing
                End SyncLock
                If Not WasCurrent Then Return
                RunInUi(Sub()
                    RaiseEvent TunnelStopped()
                    If ShowHint AndAlso ExitCode <> 0 Then Hint("内网穿透已停止，请检查中继地址或网络。", HintType.Red)
                End Sub)
            Catch ex As Exception
                Logger.Error(ex, "启动内网穿透失败")
                If ShowHint Then Hint("内网穿透启动失败：" & ex.Message, HintType.Red)
            End Try
        End Sub)
    End Sub

    Public Sub StopTunnel()
        Dim ProcessObject As Process = Nothing
        SyncLock TunnelLock
            ProcessObject = TunnelProcess
            TunnelProcess = Nothing
            TunnelAddressValue = ""
        End SyncLock
        If ProcessObject Is Nothing Then Return
        Try
            If Not ProcessObject.HasExited Then ProcessObject.Kill()
        Catch ex As Exception
            Logger.Warn(ex, "停止内网穿透失败")
        Finally
            Try
                ProcessObject.Dispose()
            Catch
            End Try
        End Try
    End Sub

    Public Function GetServerPort(Instance As McInstance) As Integer
        Try
            Dim FilePath As String = Instance.PathVersion & "server.properties"
            If FileUtils.Exists(FilePath) Then
                For Each Line As String In FileUtils.ReadAsString(FilePath).Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                    If Line.TrimStart().StartsWithF("server-port=") Then
                        Dim Port As Integer
                        Dim Value As String = Line.Substring(Line.IndexOf("="c) + 1).Trim()
                        If Integer.TryParse(Value, Port) AndAlso Port >= 1 AndAlso Port <= 65535 Then Return Port
                    End If
                Next
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取服务端端口失败")
        End Try
        Return 25565
    End Function

    Private Sub EnsureBore()
        Dim TargetPath As String = GetBorePath()
        If FileUtils.Exists(TargetPath) Then Return
        DirectoryUtils.Create(PathUtils.RemoveLastPart(TargetPath))
        Dim ZipPath As String = PathTemp & "Cache\bore.zip"
        Dim ExtractPath As String = PathTemp & "Cache\BoreExtract\"
        DirectoryUtils.Create(PathTemp & "Cache\")
        DirectoryUtils.Delete(ExtractPath)
        Dim LastError As Exception = Nothing
        For Each Url As String In BoreDownloadUrls
            Try
                NetDownloadByClient(Url, ZipPath)
                LastError = Nothing
                Exit For
            Catch ex As Exception
                LastError = ex
            End Try
        Next
        If LastError IsNot Nothing Then Throw LastError
        FileUtils.ExtractToDirectory(ZipPath, ExtractPath)
        Dim ExePath As String = Nothing
        For Each FilePath As String In DirectoryUtils.EnumerateFiles(ExtractPath, True)
            If String.Equals(Path.GetFileName(FilePath), "bore.exe", StringComparison.OrdinalIgnoreCase) Then
                ExePath = FilePath
                Exit For
            End If
        Next
        If String.IsNullOrWhiteSpace(ExePath) Then Throw New Exception("bore 压缩包中未找到可执行文件")
        FileUtils.Move(ExePath, TargetPath)
        FileUtils.Delete(ZipPath)
        DirectoryUtils.Delete(ExtractPath)
    End Sub

    Private Sub HandleTunnelLine(Line As String)
        If String.IsNullOrWhiteSpace(Line) Then Return
        Logger.Info("[内网穿透] " & Line)
        Dim Match = Regex.Match(Line, "([A-Za-z0-9\.\-]+):(\d{2,5})")
        If Not Match.Success Then Return
        Dim Address As String = Match.Groups(1).Value & ":" & Match.Groups(2).Value
        SyncLock TunnelLock
            If TunnelProcess Is Nothing OrElse TunnelAddressValue = Address Then Return
            TunnelAddressValue = Address
        End SyncLock
        RunInUi(
        Sub()
            Hint("内网穿透已开启：" & Address, HintType.Green)
            RaiseEvent TunnelReady(Address)
        End Sub)
    End Sub

    Private Sub HandleTunnelError(Line As String)
        If String.IsNullOrWhiteSpace(Line) Then Return
        Logger.Warn("[内网穿透] " & Line)
    End Sub

End Module
