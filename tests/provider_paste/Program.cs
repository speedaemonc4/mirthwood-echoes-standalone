using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Mirthwood.Echoes.Tests;

internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var form=new Form{Text="Mirthwood: Echoes · clipboard test",Width=920,Height=720,ShowInTaskbar=false};
        using var view=new WebView2{Dock=DockStyle.Fill};form.Controls.Add(view);
        string folder=Path.GetFullPath(args[0]);Directory.CreateDirectory(folder);int exit=1;
        string? assets=args.Length>1?Path.GetFullPath(args[1]):null;
        form.Shown+=async (_,_)=>{
            try{
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(folder,"webview"));
                await view.EnsureCoreWebView2Async(env);var core=view.CoreWebView2;
                await ProviderClipboard.Attach(core,()=>form.Visible&&form.ContainsFocus);
                var opened=new List<string>();
                CompanionLinks.Attach(core,"http://127.0.0.1:17841/",()=>form.Visible&&form.ContainsFocus,opened.Add);
                var writes=0;
                bool standalone=assets!=null&&args.Contains("--standalone"),failProvider=standalone;
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(_,e)=>{
                    if(e.Request.Method is "PUT" or "POST"){writes++;e.Response=env.CreateWebResourceResponse(Stream.Null,405,"Read-only test","");}
                    else {
                        var path=new Uri(e.Request.Uri).AbsolutePath;
                        if(standalone&&path=="/api/control/runtime")
                            e.Response=FixtureJson(env,new{mode="standalone",bridge=true,needsProvider=true});
                        else if(standalone&&path=="/api/control")
                            e.Response=FixtureJson(env,new{running=true,release="fixture",game=new{state="idle"},module=new{state="current",version="0.9.0"}});
                        else if(failProvider&&path=="/api/providers/openrouter")
                            e.Response=env.CreateWebResourceResponse(Stream.Null,503,"Fixture unavailable","");
                        else if(path=="/api/providers/openrouter")
                            e.Response=FixtureJson(env,new{defaultModel="echoes-test-model",conversation="",memory="",hasKey=false,endpoint="https://openrouter.ai/api/v1/chat/completions"});
                        else if(assets!=null)e.Response=FixturePage(env,assets,path);
                    }
                };
                core.Navigate("http://127.0.0.1:17841/"+(standalone?"":"#providers"));form.Activate();view.Focus();
                async Task Until(string expression){
                    for(int i=0;i<100;i++){if(await core.ExecuteScriptAsync(expression)=="true")return;await Task.Delay(80);}
                    throw new Exception("Clipboard assertion failed: "+expression);
                }
                await Until("!!document.querySelector('#default-model')");
                if(assets!=null){
                    await Until("document.querySelector('#default-model').value==='swift' && document.activeElement?.id==='start-game'");
                    await Until("document.querySelector('.provider-title h2 + .ploofy-key img')?.naturalWidth===1254 && document.querySelector('.ploofy-key img').alt==='Get a Ploofy key' && !document.querySelector('.mast .ploofy-key')");
                    await CheckHeaderLink(core,opened);
                    using var header=File.Create(Path.Combine(folder,"ploofy-header.png"));
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,header);
                }
                if(standalone){
                    await Until("location.hash==='#providers' && getComputedStyle(document.querySelector('#server-switch')).display==='none'");
                    await Until("""
                        (()=>{
                            const pick=document.querySelector('main select'), form=pick.closest('.card');
                            pick.value='openrouter';pick.dispatchEvent(new Event('change'));
                            form.querySelector('.form-actions button').click();
                            return form.inert&&pick.disabled;
                        })()
                        """);
                    await Until("document.querySelector('main select').value==='ploofy' && !document.querySelector('main select').disabled && document.querySelector('#notice').textContent.includes('503')");
                    if(writes!=0)throw new Exception("A pending provider switch allowed a stale save.");
                    failProvider=false;
                    Console.WriteLine("Standalone first-use page and failed provider switch passed");
                }
                await core.ExecuteScriptAsync("const picker=document.querySelector('main select');picker.value='openrouter';picker.dispatchEvent(new Event('change'));");
                await Until("document.querySelector('#default-model')?.value==='echoes-test-model' && !!document.querySelector('#provider-key')");
                const string sample=PasteFixture.Sample;
                var cases=new List<string>();
                foreach(string field in new[]{"provider-key","default-model"})
                foreach(string action in new[]{"button","Ctrl+V","Shift+Insert"}){
                    await core.ExecuteScriptAsync($"{{const f=document.getElementById('{field}');f.focus();f.value='preOLDend';f.setSelectionRange(3,6);}}");
                    if(action=="button"){
                        await core.ExecuteScriptAsync($"document.querySelector('#{field} + button').click()");
                    }else{
                        var v=action=="Ctrl+V";int key=v?86:45,modifier=v?2:8;
                        foreach(string type in new[]{"keyDown","keyUp"})
                            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",JsonSerializer.Serialize(new{
                                type,key=v?"v":"Insert",code=v?"KeyV":"Insert",windowsVirtualKeyCode=key,nativeVirtualKeyCode=key,modifiers=modifier}));
                    }
                    await Until($"document.getElementById('{field}').value==='pre{sample}end'");cases.Add(field+" "+action);
                }
                await Until("document.getElementById('provider-key').type==='password'");
                if(writes!=0||PasteFixture.Reads!=6)throw new Exception("Unexpected paste reads or form submission.");
                await core.ExecuteScriptAsync("const model=document.getElementById('default-model');model.value='echoes-test-model';model.dispatchEvent(new Event('input'));model.blur();");
                using(var image=File.Create(Path.Combine(folder,"provider-fields.png")))
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,image);
                File.WriteAllText(Path.Combine(folder,"paste.json"),JsonSerializer.Serialize(new{passed=cases,masked=true,networkWrites=writes,privateClipboardReads=PasteFixture.Reads,externalLinks=opened}));
                Console.WriteLine(string.Join(Environment.NewLine,cases));exit=0;
            }catch(Exception e){Console.Error.WriteLine(e.Message);}
            finally{form.Close();}
        };
        Application.Run(form);return exit;
    }

    static CoreWebView2WebResourceResponse FixtureJson(CoreWebView2Environment env, object value)=>
        env.CreateWebResourceResponse(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(value)),200,"OK","Content-Type: application/json");

    static CoreWebView2WebResourceResponse FixturePage(CoreWebView2Environment env,string assets,string path)
    {
        if(path=="/api/options")return FixtureJson(env,new{provider="ploofy"});
        if(path=="/api/providers")return FixtureJson(env,new[]{new{id="ploofy",name="Ploofy"},new{id="openrouter",name="OpenRouter"}});
        if(path=="/api/providers/ploofy")return FixtureJson(env,new{defaultModel="swift",conversation="",memory="",hasKey=false});
        var resource=path switch {
            "/"=>("index.html","text/html; charset=utf-8"),
            "/style.css"=>("style.css","text/css"),
            "/app.js"=>("app.js","application/javascript"),
            "/journal.js"=>("journal.js","application/javascript"),
            "/echoes-wreath.png"=>("echoes-wreath.png","image/png"),
            "/ploofy-key.png"=>("ploofy-key.png","image/png"),
            "/valley.webp"=>("valley.webp","image/webp"),
            _=>("", "")
        };
        return resource.Item1=="" ? env.CreateWebResourceResponse(Stream.Null,404,"Fixture route unavailable","")
            : env.CreateWebResourceResponse(File.OpenRead(Path.Combine(assets,resource.Item1)),200,"OK","Content-Type: "+resource.Item2);
    }

    static async Task CheckHeaderLink(CoreWebView2 core,List<string> opened)
    {
        const string link="document.querySelector('.provider-title .ploofy-key')";
        var url=JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync(link+".href"));
        if(url!=CompanionLinks.PloofyKeyUrl)throw new Exception("The header link does not match the allowlisted signup address.");

        await core.ExecuteScriptAsync(link+".click()");
        await core.ExecuteScriptAsync("window.open("+JsonSerializer.Serialize(url)+");window.open('https://example.invalid/')");
        await Task.Delay(200);
        if(opened.Count!=0)throw new Exception("A scripted click or pop-up opened an external browser.");

        async Task Click()
        {
            var position=JsonSerializer.Deserialize<double[]>(await core.ExecuteScriptAsync(
                "(()=>{const r="+link+".getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"))!;
            foreach(var type in new[]{"mousePressed","mouseReleased"})
                await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(
                    new{type,x=position[0],y=position[1],button="left",clickCount=1}));
        }

        await Click();
        for(int i=0;i<40&&opened.Count==0;i++)await Task.Delay(50);
        if(opened.Count!=1||opened[0]!=url)throw new Exception("The Ploofy key link did not open the expected address.");
        Console.WriteLine("Ploofy header link opens only the allowlisted address from a user click.");
    }
}

namespace Mirthwood.Echoes.Tests
{
    // This project compiles the shipping WebView bridge with a private clipboard source.
    // The button and both keyboard shortcuts still cross the real native messaging boundary.
    internal static class PasteFixture
    {
        internal const string Sample="echoes-test-P7";
        internal static int Reads {get;private set;}
        internal static string GetText(TextDataFormat format)
        {
            if(format!=TextDataFormat.UnicodeText)throw new InvalidOperationException("Unexpected paste format.");
            Reads++;
            return Sample;
        }
    }
}
