using System.Net.Http;
using System.Net.Http.Json;
using System.Drawing;
using Forms=System.Windows.Forms;

namespace Skydive;
internal static class ModelSetup
{
    internal static int Run(bool art=false,string? bundle=null)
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
        var skip=new Forms.Button{Text="Позже",Left=316,Top=105,Width=145,Height=36,FlatStyle=Forms.FlatStyle.Flat};
        window.Controls.AddRange([status,bar,skip]);
        int code=1;
        skip.Click+=(_,_)=>window.Close();
        window.FormClosing+=(_,_)=>cancel.Cancel();
        var retry=new Forms.Button{Text="Повторить",Left=152,Top=105,Width=145,Height=36,Visible=false};
        window.Controls.Add(retry);
        async void Prepare(object? sender,EventArgs args){
            retry.Visible=false;bar.Visible=true;skip.Text="Позже";
            status.Text="Проверяю движок и модель…";
            try
            {
                if(art)
                {
                    await ArtSetup.Download((label,n)=>{if(!window.IsDisposed){status.Text=label;bar.Style=Forms.ProgressBarStyle.Continuous;bar.Value=n;}},cancel.Token);
                    code=0;window.Close();return;
                }
                var ready=await Brain.Ready(cancel.Token);
                if(ready.Contains(Brain.Chat)){code=0;window.Close();return;}
                if(bundle!=null&&File.Exists(Path.Combine(bundle,"4b"))){
                    var progress=new Progress<int>(p=>{
                        if(window.IsDisposed||cancel.IsCancellationRequested)return;
                        bar.Style=Forms.ProgressBarStyle.Continuous;bar.Value=p;status.Text="Проверяю и копирую локальную модель · "+p+"%";
                    });
                    await Task.Run(()=>OfflineWeights.Install(bundle,OfflineWeights.Root,((IProgress<int>)progress).Report,cancel.Token));
                    Brain.Invalidate();
                    if((await Brain.Ready(cancel.Token)).Contains(Brain.Chat)){code=0;window.Close();return;}
                    throw new IOException("Ollama не увидела локальную модель.");
                }
                using var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromHours(4)};
                const string name="qwen3.5:4b-q4_K_M"; // Exact 3.3 GB variant from Sky's full kit.
                const string digest="d8b0f5e9760cd1682034f292d7ef72ec46f432149be0df7574bf2d6e92e38c04";
                for(int attempt=1;attempt<=3;attempt++)
                {
                    try{
                    status.Text="Загружаю "+name+"…";
                    using var post=new HttpRequestMessage(HttpMethod.Post,"http://127.0.0.1:11434/api/pull"){Content=JsonContent.Create(new{model=name,stream=true})};
                    using var response=await http.SendAsync(post,HttpCompletionOption.ResponseHeadersRead,cancel.Token);
                    response.EnsureSuccessStatusCode();
                    using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(cancel.Token));
                    bool complete=false;
                    while(await reader.ReadLineAsync(cancel.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(110),cancel.Token) is string s)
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
                    if(!complete)throw new IOException("Поток загрузки оборвался.");
                    Brain.Invalidate();
                    using var tags=await http.GetFromJsonAsync<JsonDocument>("http://127.0.0.1:11434/api/tags",cancel.Token);
                    if(tags==null||!tags.RootElement.GetProperty("models").EnumerateArray().Any(m=>
                        m.GetProperty("name").GetString()==name&&string.Equals(m.GetProperty("digest").GetString()?.Replace("sha256:",""),digest,StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Поставщик изменил версию модели Qwen. Повтори позже или используй полный комплект Sky.");
                    // Preserve an existing user model; a new install uses the verified compact variant.
                    if(!(await Brain.Ready(cancel.Token)).Contains(Brain.Chat)){
                        using var copy=await http.PostAsJsonAsync("http://127.0.0.1:11434/api/copy",new{source=name,destination=Brain.Chat},cancel.Token);
                        copy.EnsureSuccessStatusCode();
                    }
                    Brain.Invalidate();
                    if(!(await Brain.Ready(cancel.Token)).Contains(Brain.Chat))throw new IOException("Ollama не подтвердила модель.");
                    break;
                    }catch(Exception e)when(attempt<3&&!cancel.IsCancellationRequested&&e is HttpRequestException or IOException or TimeoutException or JsonException){
                        status.Text=$"Восстанавливаю загрузку · попытка {attempt+1} из 3";
                        await Task.Delay(1500*attempt,cancel.Token);
                    }
                }
                code=0;window.Close();
            }
            catch(Exception e)
            {
                if(cancel.IsCancellationRequested)return;
                Paths.Log("model-setup",e);
                status.Text=e is InvalidDataException?e.Message:e is IOException io&&(io.HResult&65535)==112?
                    "Недостаточно места для Qwen. Освободи 4 ГБ и повтори.":"Не удалось получить модель. Проверь интернет и свободное место, затем нажми «Повторить».";
                retry.Visible=true;
                bar.Visible=false;skip.Text="Закрыть";
            }
        }
        window.Shown+=Prepare;retry.Click+=Prepare;
        Forms.Application.Run(window);return code;
    }
}
