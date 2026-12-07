Public Enum McServerType
    Vanilla
    Paper
End Enum

Public Class McServerInfo
    Public ServerType As McServerType = McServerType.Vanilla
    Public VanillaName As String = ""
    Public Build As Integer = 0
    Public Jar As String = "server.jar"
    Public Url As String = ""
    Public Sha1 As String = ""
    Public RamMb As Integer = 2048

    Public Shared Function FromJson(Json As JObject) As McServerInfo
        Dim Result As New McServerInfo
        Try
            If Json IsNot Nothing Then
                If Json("ServerType") IsNot Nothing Then Result.ServerType = If(Json("ServerType").ToString().Equals("Paper", StringComparison.OrdinalIgnoreCase), McServerType.Paper, McServerType.Vanilla)
                If Json("VanillaName") IsNot Nothing Then Result.VanillaName = Json("VanillaName").ToString()
                If Json("Build") IsNot Nothing Then Result.Build = CInt(Val(Json("Build").ToString()))
                If Json("Jar") IsNot Nothing Then Result.Jar = Json("Jar").ToString()
                If Json("Url") IsNot Nothing Then Result.Url = Json("Url").ToString()
                If Json("Sha1") IsNot Nothing Then Result.Sha1 = Json("Sha1").ToString()
                If Json("RamMb") IsNot Nothing Then Result.RamMb = CInt(Val(Json("RamMb").ToString()))
            End If
        Catch ex As Exception
            Logger.Warn(ex, "读取服务端信息失败")
        End Try
        If String.IsNullOrWhiteSpace(Result.Jar) Then Result.Jar = "server.jar"
        If Result.RamMb <= 0 Then Result.RamMb = 2048
        Return Result
    End Function

    Public Function ToJson() As JObject
        Return New JObject From {
            {"ServerType", ServerType.ToString()},
            {"VanillaName", VanillaName},
            {"Build", Build},
            {"Jar", Jar},
            {"Url", Url},
            {"Sha1", Sha1},
            {"RamMb", RamMb}
        }
    End Function

    Public Function DisplayName() As String
        Select Case ServerType
            Case McServerType.Paper
                Return "服务端 · Paper " & VanillaName & If(Build > 0, " · Build " & Build, "")
            Case Else
                Return "服务端 · 原版 " & VanillaName
        End Select
    End Function
End Class

Public Module ModServer

    Public Const McServerMetaPath As String = "PCL\Server.json"
    Public Const McServerDefaultJar As String = "server.jar"

    Public McServerProcess As Process = Nothing

    Public Function McServerLogoGet() As String
        Return Logo.IconButtonServer
    End Function

    Public Function McServerInfoLoad(VersionFolder As String) As McServerInfo
        Dim MetaPath As String = VersionFolder & McServerMetaPath
        If Not FileUtils.Exists(MetaPath) Then Throw New Exception("未找到服务端配置文件：" & MetaPath)
        Return McServerInfo.FromJson(FileUtils.ReadAsJson(MetaPath))
    End Function

    Public Function McServerIsInstance(VersionFolder As String) As Boolean
        Return FileUtils.Exists(VersionFolder & McServerMetaPath)
    End Function

#Region "下载源解析"

    Public Function McServerVanillaResolve(VanillaName As String) As (Url As String, Hash As String, Size As Long)
        Dim JsonUrl As String = DlClientListGet(VanillaName)
        If String.IsNullOrWhiteSpace(JsonUrl) Then Throw New Exception("未找到 Minecraft " & VanillaName & " 的版本信息")
        Dim Json As JObject = NetRequestByLoader(DlSourceLauncherOrMetaGet(JsonUrl), IsJson:=True).DeserializeJson()
        If Json Is Nothing OrElse Json("downloads") Is Nothing Then Throw New Exception("Minecraft " & VanillaName & " 的版本信息中没有服务端下载项")
        Dim ServerToken = Json("downloads")("server")
        If ServerToken Is Nothing OrElse ServerToken("url") Is Nothing Then Throw New Exception("Mojang 没有为 Minecraft " & VanillaName & " 提供官方服务端")
        Dim Size As Long = -1
        If ServerToken("size") IsNot Nothing Then Size = CLng(Val(ServerToken("size").ToString()))
        Return (ServerToken("url").ToString(), If(ServerToken("sha1")?.ToString(), ""), Size)
    End Function

    Public Function McServerPaperResolve(VanillaName As String) As (Build As Integer, Url As String, Hash As String)
        Dim ApiUrl As String = $"https://fill.papermc.io/v3/projects/paper/versions/{VanillaName}/builds"
        Dim Json As JArray
        Try
            Json = CType(NetRequestByLoader(ApiUrl, IsJson:=True, SimulateBrowserHeaders:=True).DeserializeJson(), JArray)
        Catch ex As Exception
            Throw New Exception("获取 Paper 构建列表失败：" & ex.GetDisplay(False), ex)
        End Try
        If Json Is Nothing OrElse Not Json.Any() Then Throw New Exception("Paper 没有为 Minecraft " & VanillaName & " 提供构建")
        For Each BuildToken As JObject In Json
            Try
                If BuildToken("channel") IsNot Nothing AndAlso Not BuildToken("channel").ToString().Equals("STABLE", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim Download = BuildToken("downloads")("server:default")
                If Download Is Nothing OrElse Download("url") Is Nothing Then Continue For
                Dim Hash As String = If(Download("checksums")?("sha256")?.ToString(), "")
                Return (CInt(Val(BuildToken("id").ToString())), Download("url").ToString(), Hash)
            Catch ex As Exception
                Logger.Warn(ex, "解析 Paper 构建项失败")
            End Try
        Next
        Throw New Exception("Paper 没有为 Minecraft " & VanillaName & " 提供稳定构建")
    End Function

#End Region

#Region "写入文件"

    Public Sub McServerWriteDefaultFiles(VersionFolder As String, Info As McServerInfo)
        DirectoryUtils.Create(VersionFolder & "PCL\")
        FileUtils.Write(VersionFolder & McServerMetaPath, Info.ToJson().ToString())
        If Not FileUtils.Exists(VersionFolder & "eula.txt") Then
            FileUtils.Write(VersionFolder & "eula.txt",
                "#By changing the setting below to TRUE you are indicating your agreement to our EULA (https://aka.ms/MinecraftEULA)." & vbCrLf & "eula=false")
        End If
        If Not FileUtils.Exists(VersionFolder & "server.properties") Then
            FileUtils.Write(VersionFolder & "server.properties",
                "enable-query=false" & vbCrLf &
                "enable-rcon=false" & vbCrLf &
                "online-mode=true" & vbCrLf &
                "server-port=25565" & vbCrLf &
                "motd=" & PathUtils.GetLastPart(VersionFolder) & " 服务端")
        End If
    End Sub

#End Region

#Region "下载与安装"

    Public Sub McServerDownloadUI(Optional PresetVersion As String = "", Optional PresetName As String = "")
        Try
            If McInstanceLock.IsAnyLocked OrElse HasDownloadingTask() Then
                Hint("请在其他任务完成后，再下载服务端！", HintType.Red)
                Return
            End If
            Dim TypeChoice = MyMsgBoxSelect(New List(Of IMyRadio) From {
                New MyRadioBox With {.Text = "原版（Vanilla）"},
                New MyRadioBox With {.Text = "Paper（支持插件）"}
            }, "选择服务端类型")
            If TypeChoice Is Nothing Then Return
            Dim ServerType As McServerType = If(TypeChoice = 1, McServerType.Paper, McServerType.Vanilla)
            Dim DefaultVersion As String = If(PresetVersion, "")
            If String.IsNullOrWhiteSpace(DefaultVersion) Then
                Try
                    If DlClientListLoader.State = LoadState.Finished Then DefaultVersion = DlClientListLoader.Output.Value("latest")("release").ToString()
                Catch ex As Exception
                    Logger.Warn(ex, "获取默认 Minecraft 版本失败")
                End Try
            End If
            If String.IsNullOrWhiteSpace(DefaultVersion) Then DefaultVersion = "1.21.4"
            Dim VanillaName As String = MyMsgBoxInput("输入 Minecraft 版本",
                "将下载对应版本的" & If(ServerType = McServerType.Paper, " Paper ", "原版") & "服务端，例如 1.21.4。", DefaultVersion,
                New ObjectModel.Collection(Of Validate) From {New ValidateNullOrWhiteSpace})
            If String.IsNullOrWhiteSpace(VanillaName) Then Return
            VanillaName = VanillaName.Trim()
            Dim DefaultName As String = If(String.IsNullOrWhiteSpace(PresetName), VanillaName & If(ServerType = McServerType.Paper, "-Paper", "-Vanilla"), PresetName)
            Dim InstanceName As String = MyMsgBoxInput("输入服务端名称",
                "名称同时用作版本文件夹名，不能与已有版本重复。", DefaultName,
                New ObjectModel.Collection(Of Validate) From {New ValidateNullOrWhiteSpace, New ValidateLength(1, 30), New ValidateExcept({">", "<", "|", "\", "/", ":", "*", "?", """"})})
            If String.IsNullOrWhiteSpace(InstanceName) Then Return
            InstanceName = InstanceName.Trim()
            Dim VersionFolder As String = McFolderSelected & "versions\" & InstanceName & "\"
            If DirectoryUtils.Exists(VersionFolder) Then
                Hint("已存在同名版本或服务端！", HintType.Red)
                Return
            End If
            McServerInstallStart(VersionFolder, ServerType, VanillaName)
        Catch ex As Exception
            Logger.Error(ex, "开始下载服务端失败", LogBehavior.Toast)
        End Try
    End Sub

    Public Sub McServerInstallStart(VersionFolder As String, ServerType As McServerType, VanillaName As String)
        Dim Loaders As New List(Of LoaderBase)
        Loaders.Add(New LoaderTask(Of String, List(Of NetFile))("解析服务端下载地址",
            Sub(Task As LoaderTask(Of String, List(Of NetFile)))
                Dim Info As New McServerInfo With {.ServerType = ServerType, .VanillaName = VanillaName}
                Dim Checker As New FileChecker With {.MinSize = 1024}
                Select Case ServerType
                    Case McServerType.Paper
                        Dim Result = McServerPaperResolve(VanillaName)
                        Info.Build = Result.Build
                        Info.Url = Result.Url
                        Info.Sha1 = Result.Hash
                        Checker.Hash = Result.Hash
                    Case Else
                        Dim Result = McServerVanillaResolve(VanillaName)
                        Info.Url = Result.Url
                        Info.Sha1 = Result.Hash
                        Checker.Hash = Result.Hash
                        If Result.Size > 0 Then Checker.ActualSize = Result.Size
                End Select
                McServerWriteDefaultFiles(VersionFolder, Info)
                Dim Urls As IEnumerable(Of String) = If(ServerType = McServerType.Paper, New String() {Info.Url}, DlSourceLauncherOrMetaGet(Info.Url).ToArray())
                Task.Output = New List(Of NetFile) From {New NetFile(Urls, VersionFolder & Info.Jar, Checker)}
            End Sub) With {.ProgressWeight = 1})
        Loaders.Add(New LoaderDownload("下载服务端文件", New List(Of NetFile)) With {.ProgressWeight = 5})
        Dim Loader As New LoaderCombo(Of String)("安装 Minecraft " & VanillaName & " 服务端", Loaders) With {.OnStateChanged = AddressOf McInstallState}
        Loader.Start(VersionFolder)
        LoaderTaskbarAdd(Loader)
        FrmMain?.BtnExtraDownload?.ShowRefresh()
        FrmMain?.BtnExtraDownload?.Ribble()
    End Sub

#End Region

#Region "更新"

    Public Sub McServerUpdateStart(Instance As McInstance)
        Try
            If Instance Is Nothing OrElse Not Instance.IsServer Then Return
            If McInstanceLock.IsAnyLocked OrElse HasDownloadingTask() Then
                Hint("请在其他任务完成后，再更新服务端！", HintType.Red)
                Return
            End If
            If McServerProcess IsNot Nothing AndAlso Not McServerProcess.HasExited Then
                Hint("请先停止正在运行的服务端！", HintType.Red)
                Return
            End If
            Hint("正在检查 " & Instance.Name & " 的更新……", HintType.Blue)
            RunInThread(
            Sub()
                Try
                    Dim Info = Instance.ServerInfo
                    Dim JarPath As String = Instance.PathVersion & Info.Jar
                    Dim NewInfo As New McServerInfo With {.ServerType = Info.ServerType, .VanillaName = Info.VanillaName, .Jar = Info.Jar, .RamMb = Info.RamMb}
                    Dim Checker As New FileChecker With {.MinSize = 1024}
                    Select Case Info.ServerType
                        Case McServerType.Paper
                            Dim Result = McServerPaperResolve(Info.VanillaName)
                            If Result.Build <= Info.Build AndAlso FileUtils.Exists(JarPath) Then
                                Hint("服务端 " & Instance.Name & " 已是最新版本（Build " & Info.Build & "）！", HintType.Green)
                                Return
                            End If
                            NewInfo.Build = Result.Build
                            NewInfo.Url = Result.Url
                            NewInfo.Sha1 = Result.Hash
                            Checker.Hash = Result.Hash
                        Case Else
                            Dim Result = McServerVanillaResolve(Info.VanillaName)
                            If FileUtils.Exists(JarPath) AndAlso Not String.IsNullOrWhiteSpace(Result.Hash) AndAlso
                               String.Equals(Result.Hash, CryptographyUtils.ComputeFileHash(JarPath, CryptographyUtils.HashMethod.Sha1), StringComparison.OrdinalIgnoreCase) Then
                                Hint("服务端 " & Instance.Name & " 已是最新版本！", HintType.Green)
                                Return
                            End If
                            NewInfo.Url = Result.Url
                            NewInfo.Sha1 = Result.Hash
                            Checker.Hash = Result.Hash
                            If Result.Size > 0 Then Checker.ActualSize = Result.Size
                    End Select
                    RunInUi(Sub() McServerUpdateLoaderStart(Instance, NewInfo, Checker))
                Catch ex As Exception
                    Logger.Error(ex, "检查服务端更新失败", LogBehavior.Toast)
                End Try
            End Sub)
        Catch ex As Exception
            Logger.Error(ex, "更新服务端失败", LogBehavior.Toast)
        End Try
    End Sub

    Private Sub McServerUpdateLoaderStart(Instance As McInstance, Info As McServerInfo, Checker As FileChecker)
        Dim Loaders As New List(Of LoaderBase)
        Loaders.Add(New LoaderTask(Of String, List(Of NetFile))("准备更新服务端",
            Sub(Task As LoaderTask(Of String, List(Of NetFile)))
                Dim Urls As IEnumerable(Of String) = If(Info.ServerType = McServerType.Paper, New String() {Info.Url}, DlSourceLauncherOrMetaGet(Info.Url).ToArray())
                Task.Output = New List(Of NetFile) From {New NetFile(Urls, Instance.PathVersion & Info.Jar & ".new", Checker)}
            End Sub) With {.ProgressWeight = 0.5})
        Loaders.Add(New LoaderDownload("下载服务端更新", New List(Of NetFile)) With {.ProgressWeight = 5})
        Loaders.Add(New LoaderTask(Of String, String)("替换服务端文件",
            Sub(Task As LoaderTask(Of String, String))
                Dim NewJar As String = Instance.PathVersion & Info.Jar & ".new"
                Dim OldJar As String = Instance.PathVersion & Info.Jar
                Dim BackupJar As String = OldJar & ".bak"
                Try
                    If FileUtils.Exists(BackupJar) Then FileUtils.Delete(BackupJar)
                    If FileUtils.Exists(OldJar) Then FileUtils.Move(OldJar, BackupJar)
                    FileUtils.Move(NewJar, OldJar)
                    If FileUtils.Exists(BackupJar) Then FileUtils.Delete(BackupJar)
                Catch ex As Exception
                    If FileUtils.Exists(BackupJar) AndAlso Not FileUtils.Exists(OldJar) Then FileUtils.Move(BackupJar, OldJar)
                    Throw
                End Try
                McServerWriteDefaultFiles(Instance.PathVersion, Info)
                Task.Output = "OK"
            End Sub) With {.ProgressWeight = 0.5})
        Dim Loader As New LoaderCombo(Of String)("更新服务端 " & Instance.Name, Loaders) With {.OnStateChanged = AddressOf McServerUpdateState}
        Loader.Start(Instance.PathVersion)
        LoaderTaskbarAdd(Loader)
    End Sub

    Private Sub McServerUpdateState(Loader As LoaderBase)
        Select Case Loader.State
            Case LoadState.Finished
                Hint(Loader.Name & "成功！", HintType.Green)
                RunInUi(
                Sub()
                    McInstanceListForceRefresh = True
                    If McInstanceSelected IsNot Nothing Then McInstanceSelected.RefreshServerInfo()
                    LoaderFolderRun(McInstanceListLoader, McFolderSelected, LoaderFolderRunType.ForceRun, MaxDepth:=1, ExtraPath:="versions\")
                End Sub)
            Case LoadState.Failed
                Hint(Loader.Name & "失败：" & Loader.Error.GetDisplay(False), HintType.Red)
            Case LoadState.Canceled
                Hint(Loader.Name & "已取消！", HintType.Blue)
        End Select
    End Sub

#End Region

#Region "启动"

    Public Sub McServerLaunchStart(Instance As McInstance)
        Try
            If Instance Is Nothing OrElse Not Instance.IsServer Then Return
            If McServerProcess IsNot Nothing AndAlso Not McServerProcess.HasExited Then
                Hint("服务端 " & Instance.Name & " 正在运行中！", HintType.Red)
                Return
            End If
            If McInstanceLock.IsAnyLocked OrElse HasDownloadingTask() Then
                Hint("请在其他任务完成后，再启动服务端！", HintType.Red)
                Return
            End If
            RunInThread(
            Sub()
                Try
                    Dim SelectedJava As Java = SelectOrDownloadJava(Instance, True)
                    If SelectedJava Is Nothing Then Return
                    Dim Info = Instance.ServerInfo
                    Dim JarPath As String = Instance.PathVersion & Info.Jar
                    If Not FileUtils.Exists(JarPath) Then
                        Hint("服务端 JAR 文件不存在，请重新下载服务端！", HintType.Red)
                        Return
                    End If
                    McServerWriteDefaultFiles(Instance.PathVersion, Info)
                    Dim RamMb As Integer = Math.Max(512, Info.RamMb)
                    Dim BatPath As String = Instance.PathVersion & "PCL\启动服务端.bat"
                    Dim Bat As New StringBuilder
                    Bat.AppendLine("@echo off")
                    Bat.AppendLine("title " & Instance.Name & " 服务端")
                    Bat.AppendLine("cd /d """ & Instance.PathVersion & """")
                    Bat.AppendLine("""" & SelectedJava.JavaExePath & """ -Xms" & Math.Max(256, RamMb \ 2) & "M -Xmx" & RamMb & "M -XX:+UseG1GC -Dfile.encoding=UTF-8 -jar """ & Info.Jar & """ nogui")
                    Bat.AppendLine("echo.")
                    Bat.AppendLine("echo 服务端已停止，按任意键关闭窗口。")
                    Bat.AppendLine("pause >nul")
                    FileUtils.Write(BatPath, Bat.ToString(), Encoding.GetEncoding("GB18030"))
                    Dim StartInfo As New ProcessStartInfo With {
                        .FileName = "cmd.exe",
                        .Arguments = "/c """ & BatPath & """",
                        .WorkingDirectory = Instance.PathVersion,
                        .UseShellExecute = True,
                        .WindowStyle = ProcessWindowStyle.Normal
                    }
                    McServerProcess = StartProcess(StartInfo)
                    Hint("服务端 " & Instance.Name & " 已启动！", HintType.Green)
                    Logger.Info($"已启动服务端进程：{BatPath}")
                    Try
                        McServerProcess.WaitForExit()
                    Catch ex As Exception
                        Logger.Warn(ex, "等待服务端进程退出失败")
                    Finally
                        McServerProcess = Nothing
                        Hint("服务端 " & Instance.Name & " 已停止。", HintType.Blue)
                    End Try
                Catch ex As Exception
                    Logger.Error(ex, "启动服务端失败", LogBehavior.Toast)
                End Try
            End Sub)
        Catch ex As Exception
            Logger.Error(ex, "启动服务端失败", LogBehavior.Toast)
        End Try
    End Sub

    Public Sub McServerStop()
        Try
            If McServerProcess Is Nothing OrElse McServerProcess.HasExited Then Return
            McServerProcess.Kill()
        Catch ex As Exception
            Logger.Warn(ex, "停止服务端进程失败")
        End Try
    End Sub

#End Region

End Module
