Public Class PageDownloadServer

    ''' <summary>
    ''' 从下载页的“下载服务端”按钮进入时，预先填入的 Minecraft 版本。
    ''' </summary>
    Public Shared PendingVersion As String = ""

    Private IsFirstLoad As Boolean = True

    Public Sub New()
        InitializeComponent()
    End Sub

    Private Sub PageLoaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        RefreshVersion()
    End Sub

    Private Sub PageEntered() Handles Me.PageEnter
        RefreshVersion()
    End Sub

    Private Sub RefreshVersion()
        Try
            Dim Preset As String = PendingVersion
            If Not String.IsNullOrWhiteSpace(Preset) Then
                PendingVersion = ""
                TextVersion.Text = Preset
                IsFirstLoad = False
                Return
            End If
            If Not IsFirstLoad Then Return
            IsFirstLoad = False
            ItemVanilla.SetChecked(True, False, False)
            TextVersion.Text = GetLatestVersion()
        Catch ex As Exception
            Logger.Warn(ex, "初始化服务端下载页面失败")
        End Try
    End Sub

    Private Function GetLatestVersion() As String
        Try
            If DlClientListLoader.State = LoadState.Finished AndAlso DlClientListLoader.Output.Value IsNot Nothing Then
                Return DlClientListLoader.Output.Value("latest")("release").ToString()
            End If
        Catch ex As Exception
            Logger.Warn(ex, "获取默认 Minecraft 版本失败")
        End Try
        Return "1.21.4"
    End Function

    Private Sub BtnBack_Click(sender As Object, e As EventArgs)
        If FrmDownloadLeft IsNot Nothing Then FrmDownloadLeft.PageChange(FormMain.PageSubType.DownloadInstall)
    End Sub

    Private Sub BtnStart_Click(sender As Object, e As MouseButtonEventArgs)
        Try
            If McInstanceLock.IsAnyLocked OrElse HasDownloadingTask() Then
                Hint("请在其他任务完成后，再下载服务端！", HintType.Red)
                Return
            End If
            Dim VersionName As String = TextVersion.Text.Trim()
            If String.IsNullOrWhiteSpace(VersionName) Then
                Hint("请输入 Minecraft 版本！", HintType.Red)
                Return
            End If
            Dim Type As McServerType = McServerType.Vanilla
            If ItemPaper.Checked Then
                Type = McServerType.Paper
            ElseIf ItemFabric.Checked Then
                Type = McServerType.Fabric
            ElseIf ItemForge.Checked Then
                Type = McServerType.Forge
            ElseIf ItemNeoForge.Checked Then
                Type = McServerType.NeoForge
            ElseIf ItemQuilt.Checked Then
                Type = McServerType.Quilt
            End If
            Dim Suffix As String = McServerTypeSuffix(Type)
            Dim InstanceName As String = VersionName & Suffix
            Dim VersionFolder As String = McFolderSelected & "versions\" & InstanceName & "\"
            Dim Index As Integer = 2
            While DirectoryUtils.Exists(VersionFolder)
                InstanceName = VersionName & Suffix & "-" & Index
                VersionFolder = McFolderSelected & "versions\" & InstanceName & "\"
                Index += 1
            End While
            McServerInstallStart(VersionFolder, Type, VersionName)
            If FrmDownloadLeft IsNot Nothing Then FrmDownloadLeft.PageChange(FormMain.PageSubType.DownloadInstall)
        Catch ex As Exception
            Logger.Error(ex, "开始下载服务端失败", LogBehavior.Toast)
        End Try
    End Sub

End Class
