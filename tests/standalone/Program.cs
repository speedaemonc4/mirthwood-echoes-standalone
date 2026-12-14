// This test companion never invokes Steam or discovers the real library.
var (package,root,port)=(args[0],args[1],int.Parse(args[2]));
string steam=Path.Combine(root,"Steam");
var game=StandaloneSession.FindInLibraries(steam);
if(game!=Path.Combine(root,"Test Library","steamapps","common","Mirthwood"))throw new IOException("Wrong game directory");
using var session=new StandaloneSession(package,Path.Combine(root,"private profile"),game,Path.Combine(root,"SaveData"),port,
    (owner,command)=>{
        if(command=="play"){Console.WriteLine("intercepted");owner.Write("playing");}
        if(command=="exit")owner.End();
    });
try{
    await session.WaitForPage();
    Console.WriteLine("ready");
    await Task.WhenAny(Task.Run(()=>Console.ReadLine()),session.Completion);
}finally{
    session.End();
    await session.Completion;
    if(session.Error.Length>0)throw new IOException(session.Error);
}
