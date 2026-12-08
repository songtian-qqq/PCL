Imports System.Runtime.InteropServices

Public Class PageOtherTest

    Private Shared ReadOnly HintTexts As String() = {
        "今天也要记得喝水。",
        "遇到问题先看日志，通常比反复重装有用。",
        "模组不是越多越好，够用就行。",
        "存档记得备份，尤其是准备装新模组之前。",
        "如果游戏卡顿，可以先试试内存优化。",
        "启动器只是工具，别让它耽误玩游戏。"
    }
    Private Shared ReadOnly CaveTexts As String() = {
        "前面没有坑，放心走。",
        "前面可能有个小坑，慢一点。",
        "这条路看起来挺稳的。",
        "别急，先看看脚下。"
    }

    <DllImport("psapi.dll")>
    Private Shared Function EmptyWorkingSet(hProcess As IntPtr) As Boolean
    End Function

    Public Shared Sub StartCustomDownload(Url As String, FileName As String, Optional Folder As String = Nothing)
        If String.IsNullOrWhiteSpace(Url) Then
            Hint("下载地址不能为空。", HintType.Red)
            Return
        End If
        RunInThread(
        Sub()
            Try
                Dim TargetFolder As String = If(String.IsNullOrWhiteSpace(Folder), GetDefaultDownloadFolder(), Folder)
                DirectoryUtils.Create(TargetFolder)
                Dim TargetName As String = If(String.IsNullOrWhiteSpace(FileName), GetFileNameFromUrl(Url), FileName)
                TargetName = Path.GetFileName(TargetName)
                If String.IsNullOrWhiteSpace(TargetName) Then TargetName = "download.bin"
                Dim TargetPath As String = Path.Combine(TargetFolder, TargetName)
                Hint("正在下载 " & TargetName & "……", HintType.Blue)
                NetDownloadByClient(Url, TargetPath)
                Hint("下载完成：" & TargetPath, HintType.Green)
            Catch ex As Exception
                Logger.Error(ex, "自定义下载失败")
                Hint("下载失败：" & ex.Message, HintType.Red)
            End Try
        End Sub)
    End Sub

    Public Shared Sub Jrrp()
        Dim Value As Integer = RandomInteger(0, 100)
        Dim Message As String
        If Value >= 90 Then
            Message = "今天运气好得有点不真实，适合开新存档。"
        ElseIf Value >= 70 Then
            Message = "还不错，至少不会第一晚就被苦力怕盯上。"
        ElseIf Value >= 40 Then
            Message = "普普通通，挖矿记得带火把。"
        ElseIf Value >= 20 Then
            Message = "稍微有点背，重要操作前先备份吧。"
        Else
            Message = "今天适合挂机，不适合挑战极限生存。"
        End If
        Hint($"今日人品：{Value} / 100，{Message}", If(Value >= 60, HintType.Green, If(Value >= 30, HintType.Blue, HintType.Red)))
    End Sub

    Public Shared Sub RubbishClear()
        RunInThread(
        Sub()
            Try
                Dim Targets As String() = {PathTemp & "Cache\", PathTemp & "TaskTemp\", PathTemp & "Download\"}
                Dim TotalSize As Long = 0
                For Each Target As String In Targets
                    TotalSize += GetFolderSize(Target)
                Next
                For Each Target As String In Targets
                    Try
                        DirectoryUtils.Delete(Target)
                    Catch ex As Exception
                        Logger.Warn(ex, "清理目录失败：" & Target)
                    End Try
                Next
                Hint($"垃圾清理完成，释放了 {FormatSize(TotalSize)}。", HintType.Green)
            Catch ex As Exception
                Logger.Error(ex, "垃圾清理失败")
                Hint("垃圾清理失败：" & ex.Message, HintType.Red)
            End Try
        End Sub)
    End Sub

    Public Shared Sub MemoryOptimize(ShowHint As Boolean)
        Try
            Dim Before As ULong = My.Computer.Info.AvailablePhysicalMemory
            For Each ProcessObject As Process In Process.GetProcesses()
                Try
                    If ProcessObject.Id <> Process.GetCurrentProcess().Id Then EmptyWorkingSet(ProcessObject.Handle)
                Catch
                End Try
            Next
            GC.Collect()
            GC.WaitForPendingFinalizers()
            GC.Collect()
            Dim Freed As Long = Math.Max(0, CLng(My.Computer.Info.AvailablePhysicalMemory) - CLng(Before))
            If ShowHint Then Hint($"内存优化完成，可用内存增加了约 {FormatSize(Freed)}。", HintType.Green)
        Catch ex As Exception
            Logger.Error(ex, "内存优化失败")
            If ShowHint Then Hint("内存优化失败：" & ex.Message, HintType.Red)
        End Try
    End Sub

    Public Shared Sub MemoryOptimizeInternal(ShowHint As Boolean)
        MemoryOptimize(ShowHint)
    End Sub

    Public Shared Function GetRandomCave() As String
        Return CaveTexts(RandomInteger(0, CaveTexts.Length - 1))
    End Function

    Public Shared Function GetRandomHint() As String
        Return HintTexts(RandomInteger(0, HintTexts.Length - 1))
    End Function

    Public Shared Function GetRandomPresetHint() As String
        Return GetRandomHint()
    End Function

    Private Shared Function GetDefaultDownloadFolder() As String
        Dim Saved As String = Settings.Get(Of String)("CacheDownloadFolder")
        If Not String.IsNullOrWhiteSpace(Saved) Then Return Saved
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PCL 下载")
    End Function

    Private Shared Function GetFileNameFromUrl(Url As String) As String
        Try
            Dim PathPart As String = New Uri(Url).AbsolutePath
            Return Path.GetFileName(PathPart)
        Catch
            Return "download.bin"
        End Try
    End Function

    Private Shared Function GetFolderSize(Folder As String) As Long
        Try
            If Not Directory.Exists(Folder) Then Return 0
            Dim Size As Long = 0
            For Each FilePath As String In DirectoryUtils.EnumerateFiles(Folder, True)
                Try
                    Size += New FileInfo(FilePath).Length
                Catch
                End Try
            Next
            Return Size
        Catch
            Return 0
        End Try
    End Function

    Private Shared Function FormatSize(Size As Long) As String
        If Size < 1024 Then Return Size & " B"
        If Size < 1024 * 1024 Then Return (Size / 1024.0).ToString("0.0") & " KB"
        If Size < 1024L * 1024 * 1024 Then Return (Size / 1024.0 / 1024.0).ToString("0.0") & " MB"
        Return (Size / 1024.0 / 1024.0 / 1024.0).ToString("0.00") & " GB"
    End Function

    Private Sub PageOtherTest_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        RemoveHandler ModTunnel.TunnelReady, AddressOf TunnelReady
        RemoveHandler ModTunnel.TunnelStopped, AddressOf TunnelStopped
        AddHandler ModTunnel.TunnelReady, AddressOf TunnelReady
        AddHandler ModTunnel.TunnelStopped, AddressOf TunnelStopped
        TextDownloadFolder.Text = Settings.Get(Of String)("CacheDownloadFolder")
        Dim Relay As String = Settings.Get(Of String)("ToolP2PRelay")
        TextTunnelRelay.Text = If(String.IsNullOrWhiteSpace(Relay), ModTunnel.DefaultRelay, Relay)
        TextTunnelAddress.Text = ModTunnel.TunnelAddress
        If ModTunnel.IsTunnelRunning Then
            LabTunnelStatus.Text = "内网穿透正在运行。"
        End If
    End Sub

    Private Sub BtnMemoryOptimize_Click(sender As Object, e As RoutedEventArgs)
        LabToolStatus.Text = "正在整理内存……"
        RunInThread(
        Sub()
            MemoryOptimize(True)
            RunInUi(Sub() LabToolStatus.Text = "内存优化已完成。")
        End Sub)
    End Sub

    Private Sub BtnRubbishClear_Click(sender As Object, e As RoutedEventArgs)
        LabToolStatus.Text = "正在清理缓存……"
        RubbishClear()
        LabToolStatus.Text = "垃圾清理已开始。"
    End Sub

    Private Sub BtnJrrp_Click(sender As Object, e As RoutedEventArgs)
        Jrrp()
    End Sub

    Private Sub BtnDownloadBrowse_Click(sender As Object, e As RoutedEventArgs)
        Try
            Dim Folder As String = Dialogs.SelectFolder("选择下载文件夹", False).FirstOrDefault()
            If Not String.IsNullOrWhiteSpace(Folder) Then TextDownloadFolder.Text = Folder
        Catch ex As Exception
            Logger.Warn(ex, "选择下载文件夹失败")
        End Try
    End Sub

    Private Sub BtnDownloadStart_Click(sender As Object, e As RoutedEventArgs)
        Dim Url As String = TextDownloadUrl.Text.Trim()
        If Not (Url.StartsWithF("http://") OrElse Url.StartsWithF("https://")) Then
            Hint("请填写以 http:// 或 https:// 开头的下载地址。", HintType.Red)
            Return
        End If
        StartCustomDownload(Url, TextDownloadName.Text.Trim(), TextDownloadFolder.Text.Trim())
    End Sub

    Private Sub BtnTunnelStart_Click(sender As Object, e As RoutedEventArgs)
        Dim Port As Integer
        If Not Integer.TryParse(TextTunnelPort.Text.Trim(), Port) OrElse Port < 1 OrElse Port > 65535 Then
            Hint("本地端口必须是 1 到 65535 之间的整数。", HintType.Red)
            Return
        End If
        Dim Relay As String = TextTunnelRelay.Text.Trim()
        If String.IsNullOrWhiteSpace(Relay) Then Relay = ModTunnel.DefaultRelay
        Settings.Set("ToolP2PRelay", Relay)
        TextTunnelAddress.Text = ""
        LabTunnelStatus.Text = "正在连接中继服务器……"
        ModTunnel.StartTunnel(Port, Relay, True)
    End Sub

    Private Sub BtnTunnelStop_Click(sender As Object, e As RoutedEventArgs)
        ModTunnel.StopTunnel()
        TextTunnelAddress.Text = ""
        LabTunnelStatus.Text = "内网穿透已停止。"
    End Sub

    Private Sub BtnTunnelCopy_Click(sender As Object, e As RoutedEventArgs)
        Try
            If String.IsNullOrWhiteSpace(TextTunnelAddress.Text) Then
                Hint("还没有可复制的公网地址。", HintType.Blue)
                Return
            End If
            Clipboard.SetText(TextTunnelAddress.Text)
            Hint("公网地址已复制。", HintType.Green)
        Catch ex As Exception
            Logger.Warn(ex, "复制公网地址失败")
        End Try
    End Sub

    Private Sub TunnelReady(Address As String)
        RunInUi(
        Sub()
            TextTunnelAddress.Text = Address
            LabTunnelStatus.Text = "公网地址已就绪，复制给朋友即可。"
        End Sub)
    End Sub

    Private Sub TunnelStopped()
        RunInUi(
        Sub()
            TextTunnelAddress.Text = ""
            LabTunnelStatus.Text = "内网穿透已停止。"
        End Sub)
    End Sub

End Class
