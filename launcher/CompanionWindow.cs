using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class CompanionWindow : Form
{
    const string Address="http://127.0.0.1:17841/";
    readonly WebView2 browser=new(){Dock=DockStyle.Fill};
    readonly Label notice=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,AutoSize=false,
        ForeColor=Color.FromArgb(51,66,48),BackColor=Color.FromArgb(240,235,216),Font=new Font("Georgia",15)};
    readonly SemaphoreSlim transition=new(1);
    readonly System.Windows.Forms.Timer pulse=new(){Interval=1500};
    readonly Icon? windowIcon=File.Exists(IconPath)?new Icon(IconPath):null;
    static string IconPath=>Path.Combine(AppContext.BaseDirectory,"mirthwood-echoes.ico");
    IWindowSession? session;
    bool initialized,ending,closed,restoreBackend,backendOn;
    bool Up=>initialized&&!ending&&Visible&&WindowState!=FormWindowState.Minimized;
#if ECHOES_STANDALONE
    string game="";
    bool external;
    static void OpenBrowser()
    {
        using var opened=Process.Start(new ProcessStartInfo(Address){UseShellExecute=true});
    }
#else
    string distro="";
#endif

    public CompanionWindow()
    {
        if(windowIcon is not null)Icon=windowIcon;
        Text=ModIdentity.Name;StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1160,800);MinimumSize=new Size(440,420);
        Controls.Add(browser);Controls.Add(notice);ShowNotice("Opening Mirthwood: Echoes…");
        Shown+=async (_,_)=>await Initialize();
        Resize+=async (_,_)=>{
            if(!initialized||ending)return;
            if(WindowState==FormWindowState.Minimized){restoreBackend|=backendOn;session?.End();}
            await Reconcile();
        };
        FormClosing+=(_,e)=>{
            if(closed)return;
            e.Cancel=true;
            if(ending)return;
            ending=true;pulse.Stop();session?.End();ShowNotice("Closing Mirthwood: Echoes…");
            BeginInvoke(async ()=>{await Reconcile();closed=true;Close();});
        };
        pulse.Tick+=(_,_)=>{if(Up)session?.Write(GameOpen()?"playing":"idle");};
    }
    static bool GameOpen()
    {
        var games=Process.GetProcessesByName("Mirthwood");
        foreach(var game in games)game.Dispose();return games.Length>0;
    }
    void ShowNotice(string message){notice.Text=message;notice.Visible=true;notice.BringToFront();}
    async Task Initialize()
    {
        try{
#if ECHOES_STANDALONE
            game=StandaloneSession.FindGame()??"";
            if(game==""){
                using var choose=new FolderBrowserDialog{Description="Select the Steam folder containing Mirthwood.exe",UseDescriptionForTitle=true,ShowNewFolderButton=false};
                if(choose.ShowDialog(this)!=DialogResult.OK){Close();return;}
                game=choose.SelectedPath;
                if(!StandaloneSession.IsGame(game))throw new IOException("Select the installed Mirthwood folder in steamapps\\common.");
            }
#else
            distro=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"distro.txt")).Trim();
#endif
            var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MirthwoodEchoes","WebView");
            CoreWebView2Environment env;
#if ECHOES_STANDALONE
            try{env=await CoreWebView2Environment.CreateAsync(null,profile);}
            catch(WebView2RuntimeNotFoundException){
                // Keep the same visible owner and loopback server on Windows without WebView2.
                external=true;browser.Visible=false;
                var reopen=new Button{Dock=DockStyle.Bottom,Height=52,Text="Open Echoes in your browser"};
                reopen.Click+=(_,_)=>{if(Up&&session?.Ending==false)try{OpenBrowser();}catch(System.ComponentModel.Win32Exception){}};
                Controls.Add(reopen);reopen.BringToFront();
                initialized=true;pulse.Start();await Reconcile();return;
            }
#else
            env=await CoreWebView2Environment.CreateAsync(null,profile);
#endif
            await browser.EnsureCoreWebView2Async(env);
            if(ending)return;
            var core=browser.CoreWebView2;
            core.Settings.IsStatusBarEnabled=false;core.Settings.AreDevToolsEnabled=false;
            await ProviderClipboard.Attach(core,()=>Up&&ContainsFocus);
            core.NavigationStarting+=(_,e)=>{if(!e.Uri.StartsWith(Address,StringComparison.Ordinal))e.Cancel=true;};
            CompanionLinks.Attach(core,Address,()=>Up&&ContainsFocus,url=>{
                try{using var opened=Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
                catch(System.ComponentModel.Win32Exception){
                    MessageBox.Show(this,"Open ploofy.ai in your browser to get an API key.",ModIdentity.Name);
                }
            });
            core.ProcessFailed+=(_,e)=>{
                if(!ending&&e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                    Close();
            };
            core.NavigationCompleted+=(_,e)=>{
                if(!Up||session==null)return;
                if(!e.IsSuccess){
                    if(e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
                    session.End();ShowNotice("The Web UI could not be displayed ("+e.WebErrorStatus+"). Reopen Mirthwood: Echoes to retry.");return;
                }
                notice.Visible=false;browser.Focus();
            };
            initialized=true;pulse.Start();await Reconcile();
        }catch(Exception e){if(!ending)ShowNotice("Mirthwood: Echoes could not open.\n\n"+e.Message);}
    }
    async Task Reconcile()
    {
        await transition.WaitAsync();
        try{
            if(!Up){
                if(session!=null)await StopSession();
                return;
            }
            if(session!=null){
                if(!session.Ending&&!session.Completion.IsCompleted)return;
                await StopSession();if(!Up)return;
            }
            ShowNotice("Opening Mirthwood: Echoes…");
            for(int attempt=0; ;attempt++){
#if ECHOES_STANDALONE
                var current=new StandaloneSession(AppContext.BaseDirectory,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MirthwoodEchoes","Standalone"),
                    game,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\LocalLow\Bad Ridge Games\Mirthwood\SaveData"),
                    17841,Receive);
#else
                var current=new WindowSession(distro,Receive);
#endif
                session=current;current.Write(GameOpen()?"playing":"idle");
                try{await current.WaitForPage();break;}
                catch when(attempt<4&&Up&&current.Error.Contains("already exists",StringComparison.OrdinalIgnoreCase)){
                    await StopSession();await Task.Delay(500);
                }
                if(!Up)return;
            }
            if(!Up){await StopSession();return;}
            var live=session!;
            if(restoreBackend){
                await live.ResumeBackend();if(!Up){await StopSession();return;}
                restoreBackend=false;
            }
#if ECHOES_STANDALONE
            if(external){
                ShowNotice("Keep this window open while you play.\n\nOpen "+Address+" in your browser to use Echoes.");
                try{OpenBrowser();}catch(System.ComponentModel.Win32Exception){}
                _=Watch(live);return;
            }
#endif
            if(browser.Source?.AbsoluteUri.StartsWith(Address,StringComparison.Ordinal)==true)browser.Reload();
            else browser.CoreWebView2.Navigate(Address);
            _=Watch(live);
        }catch(Exception e){
            if(session!=null)await StopSession();
            if(Up)ShowNotice("The Web UI could not start.\n\n"+e.Message);
        }finally{transition.Release();}
    }
    async Task Watch(IWindowSession owned)
    {
        await owned.Completion;
        if(Up&&ReferenceEquals(session,owned)){
            ShowNotice("The local Web UI closed. Reopen Mirthwood: Echoes to reconnect.");
            backendOn=false;
        }
    }
    async Task StopSession()
    {
        var current=session!;session=null;backendOn=false;current.End();
        try{await current.Completion.WaitAsync(TimeSpan.FromSeconds(18));}catch(TimeoutException){}
        current.Dispose();
    }
    void Receive(IWindowSession sender,string command)
    {
        if(IsDisposed||!IsHandleCreated)return;
        try{BeginInvoke(()=>{
            if(!ReferenceEquals(sender,session)||ending)return;
            if(command=="exit"){Close();return;}
            if(command=="backend-on"||command=="backend-off"){backendOn=command=="backend-on";return;}
            if(command!="play"||!Up)return;
            try{
                if(!GameOpen())using(Process.Start(new ProcessStartInfo("steam://rungameid/2272900"){UseShellExecute=true})){}
                sender.Write(GameOpen()?"playing":"dispatched");
            }catch(Exception){sender.Write("launch-failed");}
        });}catch(InvalidOperationException){}
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){pulse.Dispose();session?.End();}
        base.Dispose(disposing);
        if(disposing)windowIcon?.Dispose();
    }
}
