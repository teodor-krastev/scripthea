using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Net.Http;
using System.Text;
using scripthea.viewer;
using scripthea.options;
using Newtonsoft.Json.Linq;
using System.Globalization;
using scripthea.SD_params;
using Newtonsoft.Json;
using Path = System.IO.Path;
using UtilsNS;
using System.Reflection;

namespace scripthea.engineAPI
{
    public static class TypeCodeChecker
    {
        public static bool ContainsVariableOfTypeCode(this object obj, TypeCode targetTypeCode)
        {
            if (obj == null) return false;

            Type type = obj.GetType();

            // Flags to include public, private, and protected instance members
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            // 1. Inspect Properties
            foreach (PropertyInfo prop in type.GetProperties(flags))
            {
                if (Type.GetTypeCode(prop.PropertyType) == targetTypeCode)
                {
                    return true;
                }
            }

            // 2. Inspect Fields (including private backing fields)
            foreach (FieldInfo field in type.GetFields(flags))
            {
                if (Type.GetTypeCode(field.FieldType) == targetTypeCode)
                {
                    return true;
                }
            }

            return false;
        }
    }
    /// <summary>
    /// Interaction logic for SD_API_UC.xaml
    /// </summary>
    public partial class SD_API_UC : UserControl
    {
        public string url { get => sd_api?.url; }
        
        private HttpClient client; ServerMonitor serverMonitor;
        public SDoptionsWindow SDopts; public SD_params_UC sd_params;
        public Options opts { get; private set; } protected SD_API sd_api; protected Forge_API forge_api; protected Comfy_API comfy_api;
        public SD_API_UC()
        {
            InitializeComponent();
            client = new HttpClient();
        }
        public void Init(ref SDoptionsWindow _SDopts, ref Options _opts, SD_params_UC _sd_params) // init and update visuals from opts
        {
            opts = _opts; SDopts = _SDopts; sd_params = _sd_params;
            if (!opts.engine.A1111 && !opts.engine.Comfy) { Log("Error: unknown API"); return; }
            switch (opts.engine.engineType)
            {
                case EngineType.forge: lbServer.Content = "A1111";
                    break;
                case EngineType.comfy: lbServer.Content = "Comfy";
                    break;
                default: lbServer.Content = "Unknown?";
                    break;
            }
            Forge_API forge_api = new Forge_API(sd_params.engines[EngineType.forge]); Comfy_API comfy_API = new Comfy_API(sd_params.engines[EngineType.comfy]);
            switch (opts.engine.engineType)
            {
                case EngineType.forge: sd_api = forge_api;
                    break;
                case EngineType.comfy: sd_api = comfy_API;
                    break;
                case EngineType.addon: // maybe later                   
                    break;
            }           
            sd_api.Init(ref SDopts, ref _opts, ref client);
            if (_SDopts is null) _SDopts = new SDoptionsWindow(opts.engine.engineType);
            if (serverMonitor is null)
            {
                serverMonitor = new ServerMonitor(url);
                serverMonitor.ChangeAwakeness -= serverAwakeness; serverMonitor.ChangeAwakeness += serverAwakeness;
                serverMonitor.StartMonitoring();
            }
        }
        public void Finish()
        {
            serverMonitor = null; GC.Collect(); GC.WaitForPendingFinalizers();
        }
        protected void Log(string txt, SolidColorBrush clr = null)
        {
            opts?.Log(txt, clr);
        }       
        public event ActivateHandler ActivateEvent;
        protected virtual void OnActivateEvent(bool oldState, bool newState)
        {
            // Check if there are any subscribers
            ActivateEvent?.Invoke(oldState, newState);
        }
        private bool _active;
        public bool active
        {
            get { return _active; }
            set
            {
                bool oldState = _active; bool newState = value;
                _active = value; 
                if (value) { lbStatus.Content = "API: active"; lbStatus.Foreground = Brushes.Green; }
                else { lbStatus.Content = "API: not active"; lbStatus.Foreground = Brushes.DarkRed; }
                OnActivateEvent(oldState, newState); // for keeping params enabled/disabled by server on/off
            }
        }
        public void serverAwakeness()
        {
            if (!Dispatcher.CheckAccess())
            {
                // If not, we need to invoke this method on the UI thread
                Dispatcher.Invoke(new Action(serverAwakeness), new object[] { });
            }
            else
            {
                if (serverMonitor is null) { active = false; return; }
                if (serverMonitor.isServerAwake is null) { active = false; return; }
                // If we're on the UI thread, update the UI directly
                active = (bool)serverMonitor.isServerAwake;
            }
        }        
        public bool GenerateImage(string imgFile, Dictionary<string, object> inParams, out Dictionary<string, object> outParams) // prompt is in inParams
        {
            outParams = null; 
            if (!Directory.Exists(Path.GetDirectoryName(imgFile))) { return false; }
            if (inParams.ContainsKey("comment")) inParams.Remove("comment");
            return sd_api.GenerateImage(imgFile, inParams, out outParams);
        }
        public Dictionary<string, object> options
        {
            get
            {
                string info = "";
                Task task = Task.Run(async () =>
                {
                    var response = await client.GetAsync($"{url}/sdapi/v1/options");
                    if (response.IsSuccessStatusCode)
                    {
                        info = await response.Content.ReadAsStringAsync();
                    }
                });
                task.Wait();
                return JsonConvert.DeserializeObject<Dictionary<string, object>>(info);
            }
            set
            {
                Task task = Task.Run(async () =>
                {
                    var content = new StringContent(JsonConvert.SerializeObject(value), Encoding.UTF8, "application/json");
                    var response = await client.PostAsync($"{url}/sdapi/v1/options", content);
                });
                task.Wait();
            }
        }
        public Dictionary<string, string> ObjDict2StrDict(Dictionary<string, object> dop)
        {
            Dictionary<string, string> sod = new Dictionary<string, string>();
            foreach (var pair in dop)
            {
                object obj = pair.Value;
                if (obj is null) continue;
                if ((obj is int) || (obj is long) || (obj is double) || (obj is string) || (obj is bool))
                    sod.Add(pair.Key, obj.ToString()); // obj.GetType().Name
            }
            return sod;
        }
        public bool CheckObjDict(ref Dictionary<string, object> dop, Dictionary<string, TypeCode>  possibles, bool correct = false)
        {
            Dictionary<string, object> dop1 = new Dictionary<string, object>(dop);
            foreach (var pair in dop)
            {
                if (correct)
                {
                    if (pair.Key == "comment") dop1.Remove("comment");
                    if (!possibles.ContainsKey(pair.Key) || (Convert.ToString(pair.Value) == "")) { dop1.Remove(pair.Key); continue; } 
                }
                else
                {
                    if (pair.Key == "comment") continue;
                    if (!possibles.ContainsKey(pair.Key)) return false; 
                    if (Convert.ToString(pair.Value) == "") return false;
                }
                string typeName = pair.Value.GetType().Name;
                TypeCode code = Type.GetTypeCode(pair.Value.GetType());
                if (code != possibles[pair.Key])
                    {  return false; } //  opts.Log("Error[2687]: in TypeCode of " + pair.Key);            
            }
            dop = new Dictionary<string, object>(dop1);
            return true;
        }
        public void SetParamsInImageInfo(Dictionary<string, object> prms, ref ImageInfo ii)
        {

        }
    }
    public class SD_API
    {
        protected SDoptionsWindow SDopts; protected Options opts; protected HttpClient client;
        public void Init(ref SDoptionsWindow _SDopts, ref Options _opts, ref HttpClient _client)
        {
            SDopts = _SDopts; opts = _opts; client = _client;
        }
        public virtual string url { get; }
        public iSDparamsUC iSDparams { get; set; }
        public virtual bool GenerateImage(string imgFile, Dictionary<string, object> inParams, out Dictionary<string, object> outParams)
        {
            outParams = new Dictionary<string, object>(); 
            return true;
        }
    }
    public class Forge_API: SD_API
    {
        public Forge_API(iSDparamsUC _iSDparams)
        {
            iSDparams = _iSDparams;
        }
        public override string url { get => "http://127.0.0.1:7860"; }
        
        public override bool GenerateImage(string imgFile, Dictionary<string, object> inParams, out Dictionary<string, object> outParams)
        {
            bool rslt = false; string info = ""; outParams = null;
            if (inParams.ContainsKey("model") && opts.engine.engineType.Equals(EngineType.forge))
            {
                string mdl = inParams["model"].ToString(); inParams.Remove("model");
                Dictionary<string, string> dct = new Dictionary<string, string> { { "sd_model_checkpoint", mdl } };
                inParams.Add("override_settings", dct);
            }
            Task task = Task.Run(async () =>
            {
                 var content = new StringContent(JsonConvert.SerializeObject(inParams, Formatting.Indented), Encoding.UTF8, "application/json");
                 var response = await client.PostAsync($"{url}/sdapi/v1/txt2img", content);
                 rslt = response.IsSuccessStatusCode;
                 if (rslt)
                 {
                     var result = await response.Content.ReadAsStringAsync();
                     dynamic data = JsonConvert.DeserializeObject(result);
                     info = data.info.Value;

                     string base64Image = data.images[0].Value.ToString();
                     byte[] imageBytes = Convert.FromBase64String(base64Image);

                     using (MemoryStream ms = new MemoryStream(imageBytes))
                     {
                         ImgUtils.SaveBitmapImageToDisk((BitmapImage)ImgUtils.MemoryStream2BitmapSource(ms), imgFile);
                     }
                 }   
                /*ForgeAPIclient forge = new ForgeAPIclient("http://127.0.0.1:7860");
                ForgeApiStatus status = await forge.ReadStatusAsync();
                Console.WriteLine("Detected: " + status.Backend);

                Console.WriteLine("Reason: " + status.DetectionReason);

                Console.WriteLine("\nFLAGS:");

                foreach (string s in status.CommandFlagNames.OrderBy(x => x))
                    Console.WriteLine(s);

                Console.WriteLine("\nENDPOINTS:");

                foreach (string s in status.Endpoints.OrderBy(x => x))
                    Console.WriteLine(s);*/
            });
            try
            {
                task.Wait();
            }
            catch (Exception e) { opts?.Log("Error[9379]: processing problem! " + e.Message); return false; }
            if (rslt)
            {
                if (!info.Equals(""))
                {
                    outParams = JsonConvert.DeserializeObject<Dictionary<string, object>>(info);
                    outParams.Remove("job_timestamp");
                    outParams["filename"] = Path.GetFileName(imgFile);
                    outParams["MD5Checksum"] = Utils.GetMD5Checksum(imgFile);
                }                
            }
            return rslt;
        }
    }
    public class Comfy_API : SD_API
    {
        public Comfy_API(iSDparamsUC _iSDparams)
        {
            iSDparams = _iSDparams;
        }
        public override string url { get => "http://127.0.0.1:8188"; }
        public override bool GenerateImage(string imgFile, Dictionary<string, object> inParams, out Dictionary<string, object> outParams)
        {
            bool rslt = false; outParams = null; long seed = 0;
            Task task = Task.Run(async () =>
            {                
                ComfyUIclass clue = new ComfyUIclass(ref opts);
                Dictionary<string, object> cParams = new Dictionary<string, object>(inParams);
                string wf, msg;
                wf = cUtils.actualWorkflow(opts.engine.ComfyTemplate, cParams);
                string wf_dir = Path.Combine(Utils.configPath, "workflows"); // for debuging
                if (Directory.Exists(wf_dir)) File.WriteAllText(Path.Combine(wf_dir, Path.ChangeExtension(opts.engine.ComfyTemplate, ".Q.json")), wf); // for debugging if the folder exists
                (rslt, msg) = cUtils.IsValidJson(wf);
                if (rslt)
                {
                    JObject historyOut = await clue.AwaitJobLive(wf, "0", output =>  { },  System.Threading.CancellationToken.None);

                    if (historyOut != null)
                    {
                        if (Directory.Exists(wf_dir)) File.WriteAllText(Path.Combine(wf_dir, Path.ChangeExtension(opts.engine.ComfyTemplate, ".H.json")), JsonConvert.SerializeObject(historyOut, Formatting.Indented));
                        (string promptId, string filename, long seedOut, string subfolder, bool success) = ComfyOutputParser.DeconOut(historyOut); 
                        if (success)
                        {
                            if (!File.Exists(SDopts.sdOpts.SDlocComfy)) opts?.Log("Error: ComfyUI bat file <" + SDopts.sdOpts.SDlocComfy + "> is not found");
                            string folder = Path.Combine(Path.GetDirectoryName(SDopts.sdOpts.SDlocComfy), "ComfyUI", "output");
                            if (!Directory.Exists(folder)) opts?.Log("Error: image output folder <" + folder + "> is missing");
                            string imagePath = Path.Combine(folder, filename); 
                            if (File.Exists(imagePath)) Utils.MoveWhenReady(imagePath, imgFile); 
                            else { Utils.TimedMessageBox("Error: image file <" + imagePath + "> not found"); rslt = false; return; }
                            seed = seedOut;
                        }
                        rslt = success;
                    }
                    else rslt = false;
                }
                else Utils.TimedMessageBox("Error: "+msg, "Error", 8000);                
            });
            try
            {
                task.Wait();
            }
            catch (Exception e) { opts?.Log("Error[9377]: processing problem! " + e.Message); return false; }
            if (rslt)
            {
                outParams = new Dictionary<string, object>(inParams);
                outParams["filename"] = Path.GetFileName(imgFile);
                outParams["MD5Checksum"] = Utils.GetMD5Checksum(imgFile);
                outParams["seed"] = seed;
            }
            return rslt;
        }
    }

}
