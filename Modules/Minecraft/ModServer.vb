Public Enum McServerType
    Vanilla
    Paper
    Fabric
    Forge
    NeoForge
    Quilt
End Enum

Public Class McServerInfo
    Public ServerType As McServerType = McServerType.Vanilla
    Public VanillaName As String = ""
    Public LoaderVersion As String = ""
    Public Build As Integer = 0
    Public Jar As String = "server.jar"
    Public Url As String = ""
    Public Sha1 As String = ""
    Public RamMb As Integer = 2048

    Public Shared Function FromJson(Json As JObject) As McServerInfo
        Dim Result As New McServerInfo
        Try
            If Json IsNot Nothing Then
                If Json("ServerType") IsNot Nothing Then
                    Select Case Json("ServerType").ToString()
                        Case "Paper", "paper" : Result.ServerType = McServerType.Paper
                        Case "Fabric", "fabric" : Result.ServerType = McServerType.Fabric
                        Case "Forge", "forge" : Result.ServerType = McServerType.Forge
                        Case "NeoForge", "neoforge" : Result.ServerType = McServerType.NeoForge
                        Case "Quilt", "quilt" : Result.ServerType = McServerType.Quilt
                        Case Else : Result.ServerType = McServerType.Vanilla
                    End Select
                End If
                If Json("VanillaName") IsNot Nothing Then Result.VanillaName = Json("VanillaName").ToString()
                If Json("LoaderVersion") IsNot Nothing Then Result.LoaderVersion = Json("LoaderVersion").ToString()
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
            {"LoaderVersion", LoaderVersion},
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
            Case McServerType.Fabric
                Return "服务端 · Fabric " & VanillaName & If(LoaderVersion = "", "", " · " & LoaderVersion)
            Case McServerType.Forge
                Return "服务端 · Forge " & VanillaName & If(LoaderVersion = "", "", " · " & LoaderVersion)
            Case McServerType.NeoForge
                Return "服务端 · NeoForge " & VanillaName & If(LoaderVersion = "", "", " · " & LoaderVersion)
            Case McServerType.Quilt
                Return "服务端 · Quilt " & VanillaName & If(LoaderVersion = "", "", " · " & LoaderVersion)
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

    Public Function McServerTypeName(ServerType As McServerType) As String
        Select Case ServerType
            Case McServerType.Paper : Return "Paper"
            Case McServerType.Fabric : Return "Fabric"
            Case McServerType.Forge : Return "Forge"
            Case McServerType.NeoForge : Return "NeoForge"
            Case McServerType.Quilt : Return "Quilt"
            Case Else : Return "原版"
        End Select
    End Function

    Public Function McServerTypeSuffix(ServerType As McServerType) As String
        Select Case ServerType
            Case McServerType.Paper : Return "-Paper"
            Case McServerType.Fabric : Return "-Fabric"
            Case McServerType.Forge : Return "-Forge"
            Case McServerType.NeoForge : Return "-NeoForge"
            Case McServerType.Quilt : Return "-Quilt"
            Case Else : Return "-Vanilla"
        End Select
    End Function

    Public Function McServerIsInstallerType(ServerType As McServerType) As Boolean
        Return ServerType = McServerType.Fabric OrElse ServerType = McServerType.Forge OrElse
               ServerType = McServerType.NeoForge OrElse ServerType = McServerType.Quilt
    End Function

    Public Function McServerIsJarType(ServerType As McServerType) As Boolean
        Return ServerType = McServerType.Vanilla OrElse ServerType = McServerType.Paper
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

    Public Function McServerFabricResolve(VanillaName As String) As (Loader As String, Url As String)
        Dim LoaderList As JArray
        Try
            LoaderList = CType(NetRequestByLoader($"https://meta.fabricmc.net/v2/versions/loader/{VanillaName}", IsJson:=True, SimulateBrowserHeaders:=True).DeserializeJson(), JArray)
        Catch ex As Exception
            Throw New Exception("获取 Fabric 加载器列表失败：" & ex.GetDisplay(False), ex)
        End Try
        If LoaderList Is Nothing OrElse Not LoaderList.Any() Then Throw New Exception("Fabric 没有为 Minecraft " & VanillaName & " 提供加载器")
        Dim LoaderVersion As String = ""
        For Each Token As JObject In LoaderList
            If Token("loader")?("stable")?.ToObject(Of Boolean)() Then
                LoaderVersion = Token("loader")("version").ToString()
                Exit For
            End If
        Next
        If String.IsNullOrWhiteSpace(LoaderVersion) Then LoaderVersion = LoaderList(0)("loader")("version").ToString()
        Dim InstallerList As JArray
        Try
            InstallerList = CType(NetRequestByLoader("https://meta.fabricmc.net/v2/versions/installer", IsJson:=True, SimulateBrowserHeaders:=True).DeserializeJson(), JArray)
        Catch ex As Exception
            Throw New Exception("获取 Fabric 安装器列表失败：" & ex.GetDisplay(False), ex)
        End Try
        If InstallerList Is Nothing OrElse Not InstallerList.Any() Then Throw New Exception("Fabric 没有可用的安装器")
        Dim InstallerVersion As String = ""
        For Each Token As JObject In InstallerList
            If Token("stable")?.ToObject(Of Boolean)() Then
                InstallerVersion = Token("version").ToString()
                Exit For
            End If
        Next
        If String.IsNullOrWhiteSpace(InstallerVersion) Then InstallerVersion = InstallerList(0)("version").ToString()
        Return (LoaderVersion, $"https://maven.fabricmc.net/net/fabricmc/fabric-installer/{InstallerVersion}/fabric-installer-{InstallerVersion}.jar")
    End Function

    Public Function McServerQuiltResolve(VanillaName As String) As (Loader As String, Url As String)
        Dim LoaderList As JArray
        Try
            LoaderList = CType(NetRequestByLoader($"https://meta.quiltmc.org/v3/versions/loader/{VanillaName}", IsJson:=True, SimulateBrowserHeaders:=True).DeserializeJson(), JArray)
        Catch ex As Exception
            Throw New Exception("获取 Quilt 加载器列表失败：" & ex.GetDisplay(False), ex)
        End Try
        If LoaderList Is Nothing OrElse Not LoaderList.Any() Then Throw New Exception("Quilt 没有为 Minecraft " & VanillaName & " 提供加载器")
        Dim LoaderVersion As String = LoaderList(0)("loader")("version").ToString()
        Dim InstallerList As JArray
        Try
            InstallerList = CType(NetRequestByLoader("https://meta.quiltmc.org/v3/versions/installer", IsJson:=True, SimulateBrowserHeaders:=True).DeserializeJson(), JArray)
        Catch ex As Exception
            Throw New Exception("获取 Quilt 安装器列表失败：" & ex.GetDisplay(False), ex)
        End Try
        If InstallerList Is Nothing OrElse Not InstallerList.Any() Then Throw New Exception("Quilt 没有可用的安装器")
        Dim InstallerUrl As String = ""
        If InstallerList(0)("url") IsNot Nothing Then
            InstallerUrl = InstallerList(0)("url").ToString()
        Else
            Dim InstallerVersion As String = InstallerList(0)("version").ToString()
            InstallerUrl = $"https://maven.quiltmc.org/repository/release/org/quiltmc/quilt-installer/{InstallerVersion}/quilt-installer-{InstallerVersion}.jar"
        End If
        Return (LoaderVersion, InstallerUrl)
    End Function

    Public Function McServerForgeResolve(VanillaName As String) As (Loader As String, Url As String)
        Dim Metadata As String = ""
        Dim BaseUrl As String = "https://maven.minecraftforge.net"
        Try
            Metadata = NetRequestByLoader("https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml", SimulateBrowserHeaders:=True)
        Catch ex As Exception
            Logger.Warn(ex, "官方 Forge 版本列表获取失败，尝试 BMCLAPI 镜像")
            Try
                Metadata = NetRequestByLoader("https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.xml", SimulateBrowserHeaders:=True)
                BaseUrl = "https://bmclapi2.bangbang93.com/maven"
            Catch ex2 As Exception
                Throw New Exception("获取 Forge 版本列表失败：" & ex2.GetDisplay(False), ex2)
            End Try
        End Try
        Dim Best As Version = Nothing
        Dim BestText As String = ""
        For Each Node In System.Xml.Linq.XDocument.Parse(Metadata).Descendants("version")
            Dim VersionText As String = Node.Value.Trim()
            If Not VersionText.StartsWithF(VanillaName & "-", True) Then Continue For
            Dim LoaderText As String = VersionText.Substring(VanillaName.Length + 1)
            Dim LoaderVersion As Version = Nothing
            Try
                LoaderVersion = New Version(LoaderText.BeforeFirst("-"))
            Catch
                Continue For
            End Try
            If Best Is Nothing OrElse LoaderVersion > Best Then
                Best = LoaderVersion
                BestText = LoaderText
            End If
        Next
        If String.IsNullOrWhiteSpace(BestText) Then Throw New Exception("Forge 没有为 Minecraft " & VanillaName & " 提供构建")
        Return (BestText, $"{BaseUrl}/net/minecraftforge/forge/{VanillaName}-{BestText}/forge-{VanillaName}-{BestText}-installer.jar")
    End Function

    Public Function McServerNeoForgeResolve(VanillaName As String) As (Loader As String, Url As String)
        Dim PackageName As String = If(VanillaName = "1.20.1", "forge", "neoforge")
        Dim ApiUrl As String = $"https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/{PackageName}"
        Dim BaseUrl As String = "https://maven.neoforged.net/releases"
        Dim VersionTexts As New List(Of String)
        Try
            Dim Json = CType(NetRequestByLoader(ApiUrl, IsJson:=True, SimulateBrowserHeaders:=True).DeserializeJson(), JObject)
            If Json Is Nothing OrElse Json("versions") Is Nothing Then Throw New Exception("版本列表格式异常")
            For Each Token In Json("versions")
                VersionTexts.Add(Token.ToString())
            Next
        Catch ex As Exception
            Logger.Warn(ex, "官方 NeoForge 版本列表获取失败，尝试 BMCLAPI 镜像")
            Try
                Dim Metadata = NetRequestByLoader($"https://bmclapi2.bangbang93.com/maven/net/neoforged/{PackageName}/maven-metadata.xml", SimulateBrowserHeaders:=True)
                For Each Node In System.Xml.Linq.XDocument.Parse(Metadata).Descendants("version")
                    VersionTexts.Add(Node.Value.Trim())
                Next
                BaseUrl = "https://bmclapi2.bangbang93.com/maven"
            Catch ex2 As Exception
                Throw New Exception("获取 NeoForge 版本列表失败：" & ex2.GetDisplay(False), ex2)
            End Try
        End Try
        If Not VersionTexts.Any() Then Throw New Exception("NeoForge 版本列表为空")
        Dim Best As Version = Nothing
        Dim BestEntry As DlNeoForgeListEntry = Nothing
        For Each VersionText In VersionTexts
            Dim Entry As DlNeoForgeListEntry
            Try
                Entry = New DlNeoForgeListEntry(VersionText)
            Catch
                Continue For
            End Try
            If Entry.Inherit <> VanillaName Then Continue For
            If Best Is Nothing OrElse Entry.Version > Best Then
                Best = Entry.Version
                BestEntry = Entry
            End If
        Next
        If BestEntry Is Nothing Then Throw New Exception("NeoForge 没有为 Minecraft " & VanillaName & " 提供构建")
        Return (BestEntry.VersionName, $"{BaseUrl}/net/neoforged/{PackageName}/{BestEntry.ApiName}/{PackageName}-{BestEntry.ApiName}-installer.jar")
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
                New MyRadioBox With {.Text = "Paper（支持插件）"},
                New MyRadioBox With {.Text = "Fabric"},
                New MyRadioBox With {.Text = "Forge"},
                New MyRadioBox With {.Text = "NeoForge"},
                New MyRadioBox With {.Text = "Quilt"}
            }, "选择服务端类型")
            If TypeChoice Is Nothing Then Return
            Dim Types = {McServerType.Vanilla, McServerType.Paper, McServerType.Fabric,
                         McServerType.Forge, McServerType.NeoForge, McServerType.Quilt}
            Dim ServerType As McServerType = Types(TypeChoice.Value)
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
                "将下载对应版本的" & McServerTypeName(ServerType) & "服务端，例如 1.21.4。", DefaultVersion,
                New ObjectModel.Collection(Of Validate) From {New ValidateNullOrWhiteSpace})
            If String.IsNullOrWhiteSpace(VanillaName) Then Return
            VanillaName = VanillaName.Trim()
            Dim DefaultName As String = If(String.IsNullOrWhiteSpace(PresetName), VanillaName & McServerTypeSuffix(ServerType), PresetName)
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
        Dim Info As McServerInfo = Nothing
        Loaders.Add(New LoaderTask(Of String, List(Of NetFile))("解析服务端下载地址",
            Sub(Task As LoaderTask(Of String, List(Of NetFile)))
                Info = New McServerInfo With {.ServerType = ServerType, .VanillaName = VanillaName}
                Dim Checker As New FileChecker With {.MinSize = 1024}
                Select Case ServerType
                    Case McServerType.Paper
                        Dim Result = McServerPaperResolve(VanillaName)
                        Info.Build = Result.Build
                        Info.Url = Result.Url
                        Info.Sha1 = Result.Hash
                        Checker.Hash = Result.Hash
                    Case McServerType.Fabric
                        Dim Result = McServerFabricResolve(VanillaName)
                        Info.LoaderVersion = Result.Loader
                        Info.Url = Result.Url
                        Info.Jar = "fabric-server-launch.jar"
                        Checker.MinSize = 64 * 1024
                    Case McServerType.Forge
                        Dim Result = McServerForgeResolve(VanillaName)
                        Info.LoaderVersion = Result.Loader
                        Info.Url = Result.Url
                        Info.Jar = "run.bat"
                        Checker.MinSize = 64 * 1024
                    Case McServerType.NeoForge
                        Dim Result = McServerNeoForgeResolve(VanillaName)
                        Info.LoaderVersion = Result.Loader
                        Info.Url = Result.Url
                        Info.Jar = "run.bat"
                        Checker.MinSize = 64 * 1024
                    Case McServerType.Quilt
                        Dim Result = McServerQuiltResolve(VanillaName)
                        Info.LoaderVersion = Result.Loader
                        Info.Url = Result.Url
                        Info.Jar = "quilt-server-launch.jar"
                        Checker.MinSize = 64 * 1024
                    Case Else
                        Dim Result = McServerVanillaResolve(VanillaName)
                        Info.Url = Result.Url
                        Info.Sha1 = Result.Hash
                        Checker.Hash = Result.Hash
                        If Result.Size > 0 Then Checker.ActualSize = Result.Size
                End Select
                McServerWriteDefaultFiles(VersionFolder, Info)
                Dim DownloadPath As String = If(McServerIsInstallerType(ServerType), VersionFolder & "PCL\installer.jar", VersionFolder & Info.Jar)
                Dim Urls As IEnumerable(Of String) = If(ServerType = McServerType.Vanilla, DlSourceLauncherOrMetaGet(Info.Url).ToArray(), New String() {Info.Url})
                Task.Output = New List(Of NetFile) From {New NetFile(Urls, DownloadPath, Checker)}
            End Sub) With {.ProgressWeight = 1})
        Loaders.Add(New LoaderDownload("下载服务端文件", New List(Of NetFile)) With {.ProgressWeight = 5})
        If McServerIsInstallerType(ServerType) Then
            Loaders.Add(New LoaderTask(Of String, String)("安装 " & McServerTypeName(ServerType) & " 服务端",
                Sub(Task As LoaderTask(Of String, String))
                    McServerRunInstaller(VersionFolder, VersionFolder & "PCL\installer.jar", Info, Task)
                End Sub) With {.ProgressWeight = 8})
        End If
        Dim Loader As New LoaderCombo(Of String)("安装 Minecraft " & VanillaName & " " & McServerTypeName(ServerType) & " 服务端", Loaders) With {.OnStateChanged = AddressOf McInstallState}
        Loader.Start(VersionFolder)
        LoaderTaskbarAdd(Loader)
        FrmMain?.BtnExtraDownload?.ShowRefresh()
        FrmMain?.BtnExtraDownload?.Ribble()
    End Sub

    Private Sub McServerRunInstaller(VersionFolder As String, InstallerPath As String, Info As McServerInfo, Task As LoaderTask(Of String, String))
        Try
            If Info Is Nothing Then Throw New Exception("服务端信息为空")
            Dim Instance As New McInstance(VersionFolder)
            Dim Java = SelectOrDownloadJava(Instance, True, Task.CreateCancellationToken, Task.CreateSyncProgressProvider(0, 0.2))
            If Java Is Nothing Then Throw New OperationCanceledException
            Dim Arguments As String
            Select Case Info.ServerType
                Case McServerType.Fabric
                    Arguments = $"-jar ""{InstallerPath}"" server -mcversion {Info.VanillaName} -loader {Info.LoaderVersion} -downloadMinecraft"
                Case McServerType.Quilt
                    Arguments = $"-jar ""{InstallerPath}"" install server {Info.VanillaName} {Info.LoaderVersion} --install-dir=""{PathUtils.RemoveSlashSuffix(VersionFolder)}"" --download-server"
                Case Else
                    Arguments = $"-jar ""{InstallerPath}"" --installServer"
            End Select
            Dim StartInfo As New ProcessStartInfo With {
                .FileName = Java.JavaExePath,
                .Arguments = Arguments,
                .WorkingDirectory = VersionFolder,
                .UseShellExecute = False,
                .CreateNoWindow = True
            }
            Logger.Info($"开始运行 {Info.ServerType} 服务端安装器：{InstallerPath}")
            Using P As Process = StartProcess(StartInfo)
                P.WaitForExit()
                If P.ExitCode <> 0 Then Throw New Exception(McServerTypeName(Info.ServerType) & " 安装器退出码为 " & P.ExitCode)
            End Using
            Task.Progress = 0.9
            Select Case Info.ServerType
                Case McServerType.Fabric
                    Info.Jar = "fabric-server-launch.jar"
                    If Not FileUtils.Exists(VersionFolder & Info.Jar) Then Throw New Exception("Fabric 安装器没有生成 fabric-server-launch.jar")
                Case McServerType.Quilt
                    Info.Jar = "quilt-server-launch.jar"
                    If Not FileUtils.Exists(VersionFolder & Info.Jar) Then Throw New Exception("Quilt 安装器没有生成 quilt-server-launch.jar")
                Case Else
                    Dim RunBat As String = VersionFolder & "run.bat"
                    If Not FileUtils.Exists(RunBat) Then
                        Dim BatFiles = DirectoryUtils.EnumerateFiles(VersionFolder, searchPattern:="*.bat").ToList()
                        If BatFiles.Any() Then RunBat = BatFiles(0) Else Throw New Exception("安装器没有生成 run.bat，无法启动服务端")
                    End If
                    Info.Jar = PathUtils.GetLastPart(RunBat)
                    If Not FileUtils.Exists(VersionFolder & "user_jvm_args.txt") Then
                        FileUtils.Write(VersionFolder & "user_jvm_args.txt", "-Xmx" & Info.RamMb & "M")
                    End If
            End Select
            McServerWriteDefaultFiles(VersionFolder, Info)
            Try
                FileUtils.Delete(InstallerPath)
            Catch ex As Exception
                Logger.Warn(ex, "清理服务端安装器失败")
            End Try
            Task.Output = "OK"
        Catch ex As Exception
            Throw New Exception("安装 " & If(Info Is Nothing, "服务端", McServerTypeName(Info.ServerType)) & " 服务端失败", ex)
        End Try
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
                    If Info.ServerType = McServerType.Fabric OrElse Info.ServerType = McServerType.Forge OrElse
                       Info.ServerType = McServerType.NeoForge OrElse Info.ServerType = McServerType.Quilt Then
                        Hint("该服务端类型暂不支持自动更新，请重新下载服务端。", HintType.Blue)
                        Return
                    End If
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
                Dim Urls As IEnumerable(Of String) = If(Info.ServerType = McServerType.Vanilla, DlSourceLauncherOrMetaGet(Info.Url).ToArray(), New String() {Info.Url})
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
                        Hint("服务端启动文件不存在，请重新下载服务端！", HintType.Red)
                        Return
                    End If
                    McServerWriteDefaultFiles(Instance.PathVersion, Info)
                    Dim RamMb As Integer = Math.Max(512, Info.RamMb)
                    Dim BatPath As String = Instance.PathVersion & "PCL\启动服务端.bat"
                    Dim Bat As New StringBuilder
                    Bat.AppendLine("@echo off")
                    Bat.AppendLine("title " & Instance.Name & " 服务端")
                    Bat.AppendLine("cd /d """ & Instance.PathVersion & """")
                    If Info.Jar.EndsWithF(".bat", True) Then
                        Bat.AppendLine("set ""JAVA_HOME=" & SelectedJava.Folder & """")
                        Bat.AppendLine("set ""PATH=" & SelectedJava.Folder & "\bin;%PATH%""")
                        Bat.AppendLine("call """ & Info.Jar & """ nogui")
                    Else
                        Bat.AppendLine("""" & SelectedJava.JavaExePath & """ -Xms" & Math.Max(256, RamMb \ 2) & "M -Xmx" & RamMb & "M -XX:+UseG1GC -Dfile.encoding=UTF-8 -jar """ & Info.Jar & """ nogui")
                    End If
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
                    If Settings.Get(Of Boolean)("VersionServerP2P", Instance:=Instance) Then
                        ModTunnel.StartTunnel(ModTunnel.GetServerPort(Instance),
                            Settings.Get(Of String)("VersionServerP2PRelay", Instance:=Instance), True)
                    End If
                    Try
                        McServerProcess.WaitForExit()
                    Catch ex As Exception
                        Logger.Warn(ex, "等待服务端进程退出失败")
                    Finally
                        ModTunnel.StopTunnel()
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
            ModTunnel.StopTunnel()
            If McServerProcess Is Nothing OrElse McServerProcess.HasExited Then Return
            McServerProcess.Kill()
        Catch ex As Exception
            Logger.Warn(ex, "停止服务端进程失败")
        End Try
    End Sub

#End Region

End Module
