using System.ComponentModel;
using System.Runtime.InteropServices;
using Maker.Core;

namespace Maker;

sealed class SetupWizardForm : Form
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    static readonly Color Ink=Color.FromArgb(231,231,233),Muted=Color.FromArgb(171,185,205),
        Gold=Color.FromArgb(237,198,139),Mint=Color.FromArgb(118,210,190),Red=Color.FromArgb(242,154,144);
    readonly ComboBox path=new() { DropDownStyle=ComboBoxStyle.DropDown,FlatStyle=FlatStyle.Flat,
        BackColor=Color.FromArgb(16,22,32),ForeColor=Ink,AccessibleName="游戏目录或游戏文件" };
    readonly Label status,detail,found,help;
    readonly Button save;
    int revision;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SelectedGame {get;private set;}="";

    public SetupWizardForm(string? initial,string[] candidates,bool editing)
    {
        SuspendLayout();
        Text="尖塔工坊  ·  路径与环境";
        Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        StartPosition=editing?FormStartPosition.CenterParent:FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        AutoScroll=true;
        ClientSize=new Size(836,540);
        BackColor=Color.FromArgb(14,20,27);
        Font=new Font("Microsoft YaHei UI",10);
        Caption(this,"路径与环境",24,13,788,36,Gold,16);
        Caption(this,editing?"新路径在下次启动时生效，不会关闭当前工程。":"选好游戏目录就能开始编辑。只在编译 Mod 时才需要 .NET 10 SDK。",
            25,51,788,27,Muted);

        var game=Card(92,164);
        Caption(game,"01   游戏路径",18,12,182,28,Gold,12);
        found=Caption(game,"",202,12,568,28,Muted);
        found.TextAlign=ContentAlignment.MiddleRight;
        path.SetBounds(18,55,482,28);
        path.DropDownWidth=752;
        game.Controls.Add(path);
        var browse=MakeButton(game,"浏览文件夹",510,50,112);
        var scan=MakeButton(game,"全盘重新扫描",632,50,138);
        status=Caption(game,"",18,94,752,26,Red);
        detail=Caption(game,"",18,121,752,26,Muted);

        var checks=Card(270,194);
        Caption(checks,"02   环境体检",18,14,390,28,Gold,12);
        var refresh=MakeButton(checks,"重新检测",632,11,138);
        help=Caption(checks,"",18,151,752,28,Muted);
        var web=ComponentRow(checks,"WebView2 运行时（显示工坊界面）",56,false);
        var sdk=ComponentRow(checks,".NET 10 SDK x64（编译 Mod 用）",103,true);

        Caption(this,"路径保存在工坊文件夹里的 game.path，可随时更改。",24,486,445,28,Muted);
        var cancel=MakeButton(this,"取消",474,480,108,40);
        cancel.DialogResult=DialogResult.Cancel;
        CancelButton=cancel;
        save=MakeButton(this,editing?"保存配置，下次启动生效":"保存配置并启动工坊",592,480,220,40);
        save.BackColor=save.FlatAppearance.BorderColor=Mint;
        save.ForeColor=BackColor;
        save.Enabled=false;
        AcceptButton=save;
        save.Click+=async (_,_)=>await ValidatePath(true);
        path.TextChanged+=async (_,_)=>await ValidatePath(false);
        browse.Click+=(_,_)=>{
            using var dialog=new FolderBrowserDialog { Description="选择杀戮尖塔 2 游戏文件夹",ShowNewFolderButton=false };
            if(dialog.ShowDialog(this)==DialogResult.OK)path.Text=dialog.SelectedPath;
        };
        AllowDrop=true;
        DragEnter+=(_,e)=>e.Effect=e.Data?.GetDataPresent(DataFormats.FileDrop)==true?DragDropEffects.Copy:DragDropEffects.None;
        DragDrop+=(_,e)=>{
            if(e.Data is DataObject files && files.GetFileDropList() is {Count:>0} paths)path.Text=paths[0];
        };
        async Task Scan()
        {
            scan.Enabled=false;
            found.Text="正在检查各固定磁盘的常用游戏目录…";
            string input=path.Text;
            var games=await Task.Run(()=>Workspace.ScanGames(input));
            if(IsDisposed)return;
            SetCandidates(games,path.Text);
            scan.Enabled=true;
        }
        scan.Click+=async (_,_)=>await Scan();
        async Task Detect()
        {
            refresh.Enabled=false;
            help.Text="正在检测本机组件，不会自动安装。";
            web(null,false);
            sdk(null,false);
            var result=await Task.Run(SetupEnvironment.Detect);
            if(IsDisposed)return;
            web(result.WebView,result.Winget);
            sdk(result.Sdk,result.Winget);
            help.Text=result.WebView && result.Sdk?"环境已就绪。":
                result.Winget?"安装进度会显示在命令行窗口中。安装完成后请点「重新检测」。":
                "未检测到 winget，请从微软官网下载并安装缺失组件，再点「重新检测」。";
            refresh.Enabled=true;
        }
        refresh.Click+=async (_,_)=>await Detect();
        Shown+=async (_,_)=>{
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
            SetCandidates(candidates,initial);
            if(editing)await Task.WhenAll(Scan(),Detect());
            else await Detect();
        };
        ResumeLayout();
    }

    void SetCandidates(string[] games,string? input)
    {
        path.Items.Clear();
        path.Items.AddRange(games);
        found.Text=games.Length==0?"未自动找到游戏，可手动选择":$"发现 {games.Length} 个游戏目录，点下拉箭头选择";
        path.Text=string.IsNullOrWhiteSpace(input) && games.Length==1?games[0]:input;
        if(path.Text.Length==0)ShowPath(null);
    }

    async Task ValidatePath(bool saving)
    {
        int current=++revision;
        string input=path.Text;
        save.Enabled=false;
        if(string.IsNullOrWhiteSpace(input)){ShowPath(null);return;}
        status.ForeColor=Muted;
        status.Text="正在检查游戏文件…";
        detail.Text="";
        if(!saving)await Task.Delay(180);
        if(IsDisposed || current!=revision)return;
        string? directory=await Task.Run(()=>SteamPaths.NormalizeGameDirectory(input));
        if(IsDisposed || current!=revision)return;
        ShowPath(directory);
        if(!saving || directory==null)return;
        SelectedGame=directory;
        DialogResult=DialogResult.OK;
    }

    void ShowPath(string? directory)
    {
        save.Enabled=directory!=null;
        status.ForeColor=directory!=null?Mint:Red;
        status.Text=directory!=null?"✓ 已识别游戏目录（找到 SlayTheSpire2.pck 与 sts2.dll）":
            "未识别游戏目录。请在 Steam 右键游戏 → 管理 → 浏览本地文件，复制地址栏中的路径。";
        detail.Text=directory!=null?"将保存为："+directory:"可以直接粘贴路径，或把游戏文件夹、SlayTheSpire2.exe、SlayTheSpire2.pck 拖进窗口。";
    }

    Action<bool?,bool> ComponentRow(Control card,string name,int y,bool sdk)
    {
        Caption(card,name,18,y,288,36,Ink);
        var state=Caption(card,"",306,y,122,36,Muted);
        var install=MakeButton(card,"一键自动安装（winget）",428,y,194);
        var download=MakeButton(card,"微软官方下载",632,y,138);
        void Launch(bool automatic)
        {
            try
            {
                if(automatic)SetupEnvironment.Install(sdk);
                else SetupEnvironment.Download(sdk);
                help.ForeColor=Muted;
                help.Text="请按提示完成安装，然后点「重新检测」。";
            }
            catch(Win32Exception error)
            {
                help.ForeColor=Red;
                help.Text="打开失败："+error.Message;
            }
        }
        install.Click+=(_,_)=>Launch(true);
        download.Click+=(_,_)=>Launch(false);
        return (ready,winget)=>{
            state.Text=ready switch{ true=>"✓ 已就绪",false=>"⚠ 未安装",null=>"检测中…" };
            state.ForeColor=ready switch{ true=>Mint,false=>Gold,null=>Muted };
            install.Visible=download.Visible=ready==false;
            install.Enabled=winget;
            help.ForeColor=Muted;
        };
    }

    Panel Card(int y,int height)
    {
        var card=new Panel { Bounds=new Rectangle(24,y,788,height),BackColor=Color.FromArgb(24,31,43) };
        Controls.Add(card);
        return card;
    }

    static Label Caption(Control parent,string text,int x,int y,int w,int h,Color color,int size=0)
    {
        var label=new Label { Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=color,
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false };
        if(size>0)label.Font=new Font(parent.Font.FontFamily,size,FontStyle.Bold);
        parent.Controls.Add(label);
        return label;
    }

    static Button MakeButton(Control parent,string text,int x,int y,int w,int h=36)
    {
        var button=new Button { Text=text,Bounds=new Rectangle(x,y,w,h),FlatStyle=FlatStyle.Flat,
            ForeColor=Ink,BackColor=Color.FromArgb(36,48,64),Cursor=Cursors.Hand };
        button.FlatAppearance.BorderColor=Color.FromArgb(68,87,109);
        parent.Controls.Add(button);
        return button;
    }
}
