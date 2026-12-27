// Copyright (c) SnapHutaoExtended. All rights reserved.
// Licensed under the MIT license.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Snap.Hutao.Extended.WallpaperFeed
{
    internal sealed class WallpaperFeed : ServiceBase
    {
        private const string Launcher = "https://hyp-api.mihoyo.com/hyp/hyp-connect/api/getAllGameBasicInfo?launcher_id=jGHBHlcOq1&language=zh-cn&game_id=1Z8W5NHUQb";
        private const string International = "https://sg-hyp-api.hoyoverse.com/hyp/hyp-connect/api/getAllGameBasicInfo?launcher_id=VYTpXlbWo8&game_id=gopR6Cufr3&language=zh-cn";
        private const string Bing = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=zh-CN";
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private readonly string directory;
        private Task worker;

        private WallpaperFeed(string output)
        {
            ServiceName = "Snap.Hutao.Extended.WallpaperFeed";
            directory = Path.GetFullPath(output);
        }

        private static int Main(string[] args)
        {
            if (args.Length < 1 || !Path.IsPathRooted(args[0]))
            {
                return 2;
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (WallpaperFeed service = new WallpaperFeed(args[0]))
            {
                if (args.Length == 2 && args[1] == "--once")
                {
                    return service.UpdateAsync().GetAwaiter().GetResult() ? 0 : 1;
                }

                ServiceBase.Run(service);
                return 0;
            }
        }

        protected override void OnStart(string[] args)
        {
            worker = Task.Run(async delegate
            {
                while (!stop.IsCancellationRequested)
                {
                    bool complete = await UpdateAsync().ConfigureAwait(false);
                    await Task.Delay(TimeSpan.FromMinutes(complete ? 60 : 5), stop.Token).ConfigureAwait(false);
                }
            });
        }

        protected override void OnStop()
        {
            stop.Cancel();
            try
            {
                if (worker != null)
                {
                    worker.GetAwaiter().GetResult();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task<bool> UpdateAsync()
        {
            using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            using (HttpClient http = new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromSeconds(15);
                http.MaxResponseContentBufferSize = 524288;
                bool[] results = await Task.WhenAll(
                    SaveAsync(http, "launcher-cn.json", Launcher, false),
                    SaveAsync(http, "launcher-os.json", International, false),
                    SaveAsync(http, "bing.json", Bing, true)).ConfigureAwait(false);
                return Array.TrueForAll(results, result => result);
            }
        }

        private async Task<bool> SaveAsync(HttpClient http, string name, string address, bool bing)
        {
            try
            {
                using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, address))
                {
                    request.Headers.UserAgent.ParseAdd(bing ? "HutaoUE/2.1" : "HYPContainer/1.1.4.133");
                    using (HttpResponseMessage response = await http.SendAsync(request, stop.Token).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var json = new JavaScriptSerializer { MaxJsonLength = 524288, RecursionLimit = 32 };
                        var payload = json.DeserializeObject(text) as System.Collections.Generic.Dictionary<string, object>;
                        if (payload == null || !payload.ContainsKey(bing ? "images" : "data") ||
                            (bing ? !text.Contains("/th?id=") : !text.Contains("launcher-webstatic.")))
                        {
                            return false;
                        }

                        string file = Path.Combine(directory, name);
                        string temporary = file + ".tmp";
                        File.WriteAllText(temporary, text, new UTF8Encoding(false));
                        if (File.Exists(file))
                        {
                            File.Replace(temporary, file, null);
                        }
                        else
                        {
                            File.Move(temporary, file);
                        }
                    }
                }

                return true;
            }
            catch (Exception exception)
            {
                if (Environment.UserInteractive)
                {
                    Console.Error.WriteLine(name + ": " + exception.GetType().Name);
                }

                return false;
            }
        }
    }
}
