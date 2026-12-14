using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;

internal sealed class StandaloneSession : IWindowSession
{
    readonly CancellationTokenSource stop=new();
    readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly object sync=new();
    Process? server;
    string gameState="idle";
    public bool Ending=>stop.IsCancellationRequested;
    public string Error {get;private set;}="";
    public Task Completion {get;}
    public Task ResumeBackend()=>Task.CompletedTask;

    internal static bool IsGame(string path)=>File.Exists(Path.Combine(path,"Mirthwood.exe")) &&
        File.Exists(Path.Combine(path,"Mirthwood_Data","Managed","Assembly-CSharp.dll"));
    internal static string? FindGame()
    {
        var steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
        return FindInLibraries(steam);
    }
    internal static string? FindInLibraries(string steam)
    {
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Path.GetFullPath(steam)};
        var libraries=Path.Combine(steam,"steamapps","libraryfolders.vdf");
        if(File.Exists(libraries))
            foreach(Match match in Regex.Matches(File.ReadAllText(libraries),"\"path\"\\s+\"([^\"]+)\""))
            {
                string root=match.Groups[1].Value.Replace(@"\\",@"\");
                if(Path.IsPathFullyQualified(root))roots.Add(Path.GetFullPath(root));
            }
        var games=roots.Select(r=>Path.Combine(r,"steamapps","common","Mirthwood")).Where(IsGame).ToArray();
        return games.Length==1?games[0]:null;
    }

    internal StandaloneSession(string package,string state,string game,string saves,int port,Action<IWindowSession,string> receive)
    {
        Completion=Task.Run(async ()=>{
            try{
                using(var probe=new TcpListener(IPAddress.Loopback,port)){
                    try{probe.Start();}
                    catch(SocketException){throw new IOException("The Echoes port is busy. Close any other Echoes session in Dwemer Distro and try again.");}
                }
                await using var database=new StandaloneDatabase(Path.Combine(package,"postgres"),state);
                var connection=await database.StartAsync(stop.Token);
                var folder=Path.Combine(package,"app");
                var info=new ProcessStartInfo(Path.Combine(folder,"Mirthwood.Echoes.Server.exe")){
                    WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
                string signal=Guid.NewGuid().ToString("N");
                info.ArgumentList.Add("--standalone");
                info.Environment.Remove("MIRTHWOOD_ECHOES_HARNESS_ID");
                info.Environment["MIRTHWOOD_ECHOES_CONTROL"]=signal;
                info.Environment["MIRTHWOOD_ECHOES_DB"]=connection;
                info.Environment["MIRTHWOOD_ECHOES_GAME"]=game;
                info.Environment["MIRTHWOOD_ECHOES_STATE"]=state;
                info.Environment["MIRTHWOOD_ECHOES_SAVES"]=saves;
                info.Environment["MIRTHWOOD_ECHOES_PORT"]=port.ToString();
                using var child=new Process{StartInfo=info};
                child.OutputDataReceived+=(_,e)=>{
                    if(e.Data==signal+" ready")ready.TrySetResult();
                    else if(e.Data==signal+" exit")receive(this,"exit");
                    else if(e.Data==signal+" play")receive(this,"play");
                };
                // Never relay raw server logs, which may contain private conversation data.
                child.ErrorDataReceived+=(_,_)=>{};
                stop.Token.ThrowIfCancellationRequested();
                child.Start();
                try{
                    child.BeginOutputReadLine();child.BeginErrorReadLine();
                    lock(sync){server=child;Write(gameState);}
                    try{await child.WaitForExitAsync(stop.Token);}
                    catch(OperationCanceledException){
                        try{child.StandardInput.Close();}catch(IOException){}
                        try{await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));}catch(TimeoutException){}
                    }
                    if(!Ending)Error="The standalone server stopped. Check that the ZIP was fully extracted and no other Echoes session is open.";
                }finally{
                    lock(sync)server=null;
                    if(!child.HasExited){child.Kill(true);await child.WaitForExitAsync();}
                }
            }catch(OperationCanceledException) when(Ending){}
            catch(Exception e){Error=e.Message;}
        });
    }
    public async Task WaitForPage()
    {
        if(await Task.WhenAny(ready.Task,Completion,Task.Delay(TimeSpan.FromSeconds(90),stop.Token))!=ready.Task)
            throw new IOException(Error.Length!=0?Error:"The standalone server did not finish starting.");
    }
    public void Write(string line)
    {
        lock(sync){
            if(Ending)return;
            if(line is "idle" or "playing")gameState=line;
            try{server?.StandardInput.WriteLine(line);}
            catch(Exception e) when(e is IOException or InvalidOperationException){End();}
        }
    }
    public void End()=>stop.Cancel();
    public void Dispose(){End();_=Completion.ContinueWith(_=>stop.Dispose(),TaskScheduler.Default);}
}
