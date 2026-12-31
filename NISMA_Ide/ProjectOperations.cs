#if NISMA_ASSISTANT
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace NISMA_Ide;
public static partial class Program
{
    private sealed record ProjectOp(string? Project,string Op,string? Value=null,string[]? Files=null,
        bool Assistant=false,bool Confirmed=false,string? Author=null,string? Email=null);
    private static readonly SemaphoreSlim VersionLock=new(1,1);

    private static async Task<string> ProcessText(string exe,string cwd,IEnumerable<string> args,CancellationToken cancel,
        bool git=false,int seconds=35)
    {
        var info=new ProcessStartInfo(exe) { WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true };
        foreach(var arg in args) info.ArgumentList.Add(arg);
        foreach(var key in info.Environment.Keys.ToArray())
            if(key.StartsWith("GIT_",StringComparison.OrdinalIgnoreCase) || key.StartsWith("NISMA_") ||
               key.StartsWith("PAUL_") || key.EndsWith("_KEY") || key.EndsWith("_TOKEN"))
                info.Environment.Remove(key);
        if(git) { info.Environment["GIT_TERMINAL_PROMPT"]="0"; info.Environment["GIT_OPTIONAL_LOCKS"]="0"; }
        using var proc=Process.Start(info) ?? throw new IOException("Démarrage impossible.");
        proc.StandardInput.Close();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var kill=timeout.Token.Register(()=>{try{proc.Kill(true);}catch{}});
        async Task<string> Drain(StreamReader stream)
        {
            var b=new StringBuilder(); var buf=new char[4096]; int n;
            while((n=await stream.ReadAsync(buf,timeout.Token))>0)
                if(b.Length<240000)b.Append(buf,0,n);
            return b.ToString();
        }
        var stdout=Drain(proc.StandardOutput); var stderr=Drain(proc.StandardError);
        await Task.WhenAll(proc.WaitForExitAsync(timeout.Token),stdout,stderr);
        if(proc.ExitCode!=0) throw new IOException((await stderr + "\n" + await stdout).Trim());
        return await stdout;
    }

    private static async Task<object> GitOperation(string folder, ProjectOp req,CancellationToken token)
    {
        var root=Path.Combine(folder,".git");
        if(new DirectoryInfo(root).LinkTarget!=null || File.Exists(root))
            throw new IOException("Dépôt Git lié non pris en charge.");
        bool CanTrack(string name)=>Visible(name)||(!req.Assistant && Path.GetExtension(name).ToLowerInvariant() is
            ".png" or ".jpg" or ".jpeg" or ".svg" or ".pdf" or ".webp" or ".gif" or ".odt" or ".docx" or ".xlsx" or ".yaml" or ".yml");
        var noHooks=OperatingSystem.IsWindows()?"NUL":"/dev/null";
        Task<string> Run(params string[] args)=> ProcessText("git",folder,
            new[]{"--no-pager","--literal-pathspecs","-c","core.hooksPath="+noHooks,"-c","core.fsmonitor=false",
            "-c","commit.gpgSign=false","-c","core.quotePath=false"}.Concat(args),token,true);
        if(req.Op=="init" && !Directory.Exists(root)) await Run("init","-b","main");
        if(!Directory.Exists(root)) {
            if(req.Op!="status")throw new IOException("Initialisez le dépôt depuis l’onglet Git.");
            return new { initialized=false };
        }
        foreach(var name in new[]{"HEAD","config","index","objects","refs","logs","info"})
            if(new FileInfo(Path.Combine(root,name)).LinkTarget!=null || new DirectoryInfo(Path.Combine(root,name)).LinkTarget!=null)
                throw new IOException("Métadonnées Git liées non prises en charge.");
        if(File.Exists(Path.Combine(root,"commondir")) || File.Exists(Path.Combine(root,"objects","info","alternates")))
            throw new IOException("Dépôt Git partagé non pris en charge.");
        var config=await Run("config","--local","--no-includes","--name-only","--list");
        if(config.Split('\n').Any(k=>k.StartsWith("filter.")|| k.StartsWith("include") || k is "core.worktree" or "core.sshcommand" or "core.alternateRefsCommand"))
            throw new IOException("Ce dépôt emploie une configuration Git externe. Utilisez Git en ligne de commande.");
        var top=(await Run("rev-parse","--show-toplevel")).Trim();
        if(!Path.GetFullPath(top).Equals(Path.GetFullPath(folder),OperatingSystem.IsWindows()?
            StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)) throw new IOException("Racine Git différente du projet.");
        var hasHead=(await Run("rev-parse","--verify","--quiet","HEAD").ContinueWith(t=>t.IsCompletedSuccessfully?t.Result:"",token)).Trim()!="";
        if(req.Op is "branch" or "switch")
        {
            var branch=(req.Value??"").Trim();
            if(branch.Length==0 || branch.StartsWith('-') || branch.Contains('@') || !hasHead)
                throw new IOException("Nom de branche ou premier commit manquant.");
            await Run("check-ref-format","--branch",branch);
            if(req.Op=="branch")await Run("branch",branch);
            else {
                if((await Run("status","--porcelain")).Length>0)throw new IOException("Enregistrez les changements avant de changer de branche.");
                await Run("switch","--no-guess",branch);
            }
        }
        if(req.Op=="commit")
        {
            string message=(req.Value??"").Trim();
            if(message.Length is 0 or > 1000 || req.Files is not {Length:>0 and <=200})
                throw new IOException("Choisissez les fichiers et indiquez un message de commit.");
            foreach(var name in req.Files)
            {
                var file=CheckedPath(folder,name);
                if(!CanTrack(name) || Directory.Exists(file) || name.StartsWith('-') || name.Contains('\n'))
                    throw new IOException("Fichier non autorisé.");
            }
            var who=new List<string>();
            if(!req.Assistant && !string.IsNullOrWhiteSpace(req.Author) && !string.IsNullOrWhiteSpace(req.Email))
                who.AddRange(["-c","user.name="+req.Author,"-c","user.email="+req.Email]);
            if((await Run("diff","--cached","--name-only")).Length!=0)
                throw new IOException("Index Git déjà préparé. Terminez le commit en cours avant de continuer.");
            // Index initialement vide. Restaurer les chemins préparés en cas d’échec.
            await Run(["add","--",..req.Files]);
            try { await Run([..who,"commit","--only","-m",message,"--",..req.Files]); }
            catch { await Run(["reset","--quiet","--",..req.Files]); throw; }
            hasHead=true;
        }
        var branchName=(await Run("branch","--show-current")).Trim();
        var branches=(await Run("branch","--format=%(refname:short)")).Split('\n',StringSplitOptions.RemoveEmptyEntries);
        var log=hasHead?(await Run("log","-20","--format=%h %s")).Trim():"";
        var changes=(await Run("status","--porcelain=v1","-z","--no-renames","-uall")).Split('\0',StringSplitOptions.RemoveEmptyEntries)
            .Where(s=>s.Length>3 && CanTrack(s[3..]) && !s[3..].Split('/').Any(p=>p.StartsWith('.')))
            .Select(s=>new{file=s[3..],status=s[..2].Trim()}).ToArray();
        return new {initialized=true,branch=branchName,branches,changes,log};
    }

    private static async Task<object> TerminalOperation(string folder,ProjectOp req,SpaceOptions space,
        WorkspaceStore store,CancellationToken cancel)
    {
        var command=req.Value?.Trim()??"";
        if(command.Length is <1 or >16000 || space.Terminal=="teaching" || store.Level(space,"terminal")==0)
            throw new IOException("Terminal indisponible pour ce projet.");
        bool system=space.Terminal=="expert" && space.SystemShell && store.Level(space,"system")!=0;
        if(system)
        {
            if(!req.Confirmed && space.Confirmation!="none") throw new IOException("Confirmez la commande système.");
            var text=OperatingSystem.IsWindows()
                ? await ProcessText("cmd.exe",folder,["/d","/s","/c",command],cancel)
                : await ProcessText("/bin/sh",folder,["-c",command],cancel);
            return new {output=text};
        }
        // Pas de shell hôte dans le mode projet, y compris si aucun conteneur n'est installé.
        if(command=="pwd")return new {output="/project"};
        if(command is "ls" or "dir")return new {output=string.Join('\n',VisibleFiles(folder,""))};
        if(command.StartsWith("cat "))return new {output=ReadHome(folder,new AssistantAction("read_home",null,command[4..]))};
        var runtime=McpPresets.FindExecutable("podman")??McpPresets.FindExecutable("docker");
        if(runtime==null)throw new IOException("Commandes disponibles : pwd, ls et cat. Pour exécuter des scripts, installez Podman ou Docker et l’image locale paul-science.");
        var image=Environment.GetEnvironmentVariable("PAUL_SCIENCE_IMAGE")??"paul-science:local";
        if(folder.Contains(','))throw new IOException("Chemin de montage non pris en charge.");
        var output=await ProcessText(runtime,folder,["run","--rm","--pull=never","--network=none",
            "--memory=768m","--cpus=1","--pids-limit=64","--cap-drop=ALL","--security-opt=no-new-privileges",
            "--read-only","--tmpfs","/tmp:rw,exec,size=256m","--user","65534:65534","--env","HOME=/tmp",
            "--mount","type=bind,src="+folder+",dst=/project,readonly","-w","/project",image,
            "timeout","25","/bin/sh","-c",command],cancel);
        return new {output};
    }

    private static void MapProjectOperations(WebApplication app,SettingsStore store,WorkspaceStore spaces)
    {
        app.MapPost("/api/workspace/run",async (HttpContext http,ProjectOp req)=>{
            if(!LocalAssistant(http)) return Results.Json(new{ok=false,error="Action non autorisée."},statusCode:403);
            try
            {
                if(string.IsNullOrWhiteSpace(req.Project)) throw new IOException("Ouvrez un projet du Home.");
                var folder=CheckedPath(store.Home,req.Project,true);
                if(!Directory.Exists(folder) || folder==Path.TrimEndingDirectorySeparator(store.Home))
                    throw new IOException("Dossier de projet non disponible.");
                var space=spaces.Get(req.Project);
                var tool=req.Op=="command"?"terminal_run":req.Op=="status"?"git_status":"git_commit";
                if(req.Assistant && (!Permitted(spaces,space,tool) || (Needs(spaces,space,tool)&&!req.Confirmed)
                    || req.Op is not ("status" or "commit" or "command"))) return Results.Json(new{ok=false,error="Action non autorisée."},statusCode:403);
                object result;
                if(req.Assistant && req.Op=="command" && spaces.Level(space,"simulate")==0 &&
                    req.Value is not ("ls" or "pwd" or "dir") && !(req.Value??"").StartsWith("cat "))throw new IOException("Calcul désactivé.");
                if(req.Op=="command") result=await TerminalOperation(folder,req,space,spaces,http.RequestAborted);
                else
                {
                    if(spaces.Level(space,"git")==0) throw new IOException("Git désactivé pour ce projet.");
                    await VersionLock.WaitAsync(http.RequestAborted);
                    try { result=await GitOperation(folder,req,http.RequestAborted); }
                    finally { VersionLock.Release(); }
                }
                return Results.Ok(new{ok=true,result});
            }
            catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException or
                OperationCanceledException or System.ComponentModel.Win32Exception)
            {
                var text=e is OperationCanceledException?"Délai dépassé.":e.Message;
                return Results.BadRequest(new {ok=false,error=text[..Math.Min(text.Length,1200)]});
            }
        });
    }
}
#endif
