using System.Net.Http;
using System.Net.Http.Json;
using System.Drawing;
using Forms=System.Windows.Forms;

namespace Skydive;
internal static class ModelSetup
{
    internal static int Run(bool art=false)
    {
        Forms.Application.EnableVisualStyles();
        using var cancel=new CancellationTokenSource();
        using var window=new Forms.Form
        {
            Text="Skydive · Локальные модели",Width=500,Height=208,MaximizeBox=false,FormBorderStyle=Forms.FormBorderStyle.FixedDialog,
            StartPosition=Forms.FormStartPosition.CenterScreen,BackColor=Color.FromArgb(22,35,60),ForeColor=Color.White,
            Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!),Font=new Font("Segoe UI",10)
        };
        var status=new Forms.Label{Text="Проверяю установленные модели…",Left=20,Top=18,Width=442,Height=49};
        var bar=new Forms.ProgressBar{Top=74,Left=20,Width=442,Height=12,Style=Forms.ProgressBarStyle.Marquee};
        var skip=new Forms.Button{Text="Пропустить",Left=316,Top=105,Width=145,Height=36,FlatStyle=Forms.FlatStyle.Flat};
        window.Controls.AddRange([status,bar,skip]);
        int code=1;
        skip.Click+=(_,_)=>window.Close();
        window.FormClosing+=(_,_)=>cancel.Cancel();
        window.Shown+=async (_,_)=>{
            try
            {
                if(art)
                {
                    await ArtSetup.Download((label,n)=>{if(!window.IsDisposed){status.Text=label;bar.Style=Forms.ProgressBarStyle.Continuous;bar.Value=n;}},cancel.Token);
                    code=0;window.Close();return;
                }
                var ready=await Brain.Ready(cancel.Token);
                using var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromHours(4)};
                foreach(var name in new[]{Brain.Chat})
                {
                    if(ready.Contains(name))continue;
                    status.Text="Загружаю "+name+"…";
                    using var post=new HttpRequestMessage(HttpMethod.Post,"http://127.0.0.1:11434/api/pull"){Content=JsonContent.Create(new{model=name,stream=true})};
                    using var response=await http.SendAsync(post,HttpCompletionOption.ResponseHeadersRead,cancel.Token);
                    response.EnsureSuccessStatusCode();
                    using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(cancel.Token));
                    bool complete=false;
                    while(await reader.ReadLineAsync(cancel.Token) is string s)
                    {
                        using var d=JsonDocument.Parse(s);var obj=d.RootElement;
                        if(obj.TryGetProperty("error",out var err))throw new IOException(err.GetString());
                        if(obj.TryGetProperty("status",out var info)&&info.GetString()=="success")complete=true;
                        if(obj.TryGetProperty("total",out var total) && obj.TryGetProperty("completed",out var part)&&total.GetInt64()>10_000_000)
                        {
                            bar.Style=Forms.ProgressBarStyle.Continuous;
                            bar.Value=(int)Math.Clamp(100d*part.GetInt64()/total.GetInt64(),0,100);
                            status.Text=$"{name}   ·   {bar.Value}%\n{part.GetInt64()/1000000} из {total.GetInt64()/1000000} МБ";
                        }
                    }
                    if(!complete)throw new IOException();
                }
                code=0;window.Close();
            }
            catch(Exception e)
            {
                if(cancel.IsCancellationRequested)return;
                Paths.Log("model-setup",e);
                status.Text="Модель не загрузилась. Голос и управление доступны. Для повтора открой установщик ещё раз.";
                bar.Visible=false;skip.Text="Закрыть";
            }
        };
        Forms.Application.Run(window);return code;
    }
}
