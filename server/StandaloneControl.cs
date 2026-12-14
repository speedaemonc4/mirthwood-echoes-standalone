#if ECHOES_STANDALONE
// The desktop companion owns Steam and the session lifetime. Commands use inherited pipes only.
internal sealed class StandaloneControl
{
    internal static readonly TaskCompletionSource Listening=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly string signal;
    readonly object sync=new();
    bool playing;
    DateTime pending;
    string error="";
    public StandaloneControl()
    {
        signal=Environment.GetEnvironmentVariable("MIRTHWOOD_ECHOES_CONTROL")??"";
        if(!Guid.TryParseExact(signal,"N",out _)||!Console.IsInputRedirected)
            throw new InvalidOperationException("Missing desktop companion.");
        Environment.SetEnvironmentVariable("MIRTHWOOD_ECHOES_CONTROL",null);
    }
    void Send(string command)=>Console.WriteLine(signal+" "+command);
    object Game()
    {
        lock(sync){
            if(!playing&&pending!=default&&pending<=DateTime.UtcNow){
                pending=default;error="Steam did not start Mirthwood. Check Steam and try again.";
            }
            return new{running=true,release=ModIdentity.Version,state=playing?"running":pending!=default?"starting":"idle",error};
        }
    }
    public void Map(WebApplication app)
    {
        app.MapGet("/api/control/runtime",async(Providers providers)=>new{
            mode="standalone",bridge=true,needsProvider=await providers.SetupNeeded()});
        app.MapGet("/api/control",(ModuleInstaller installer)=>{
            var installed=installer.Status;
            return new{running=true,release=ModIdentity.Version,game=Game(),
                module=new{state=installed.Status=="ready"?"current":installed.Status,installed.Version,installed.Detail}};
        });
        app.MapGet("/api/control/game",()=>Game());
        app.MapPost("/api/control/game",async(ModuleInstaller installer,Providers providers,CancellationToken ct)=>{
            if(await providers.SetupNeeded())throw new UserError("Open LLM Provider / Models and save your API key or configure your preferred provider.",409);
            var check=await installer.Check(ct);
            if(check.Status!="ready")throw new UserError(check.Detail,409);
            lock(sync){
                if(!playing&&pending<=DateTime.UtcNow){
                    error="";pending=DateTime.UtcNow.AddMinutes(2);Send("play");
                }
                return Game();
            }
        });
        app.MapPost("/api/control/module",(ModuleInstaller installer,CancellationToken ct)=>installer.Check(ct));
        app.MapPost("/api/control/exit",(HttpContext context)=>{
            context.Response.OnCompleted(()=>{Send("exit");return Task.CompletedTask;});
            return new{mode="standalone"};
        });
    }
    public async Task Run(WebApplication app)
    {
        Send("ready");
        var input=Task.Run(()=>{
            while(Console.ReadLine() is string line){
                lock(sync){
                    if(line=="playing"){playing=true;pending=default;error="";}
                    if(line=="idle")playing=false;
                    if(line=="launch-failed"){pending=default;error="Could not open Steam. Start Steam and try again.";}
                }
            }
        });
        // EOF includes abrupt termination of the owning window.
        await Task.WhenAny(input,Task.Delay(Timeout.Infinite,app.Lifetime.ApplicationStopping));
        await app.StopAsync(TimeSpan.FromSeconds(6));
        await app.DisposeAsync();
    }
}
#endif
