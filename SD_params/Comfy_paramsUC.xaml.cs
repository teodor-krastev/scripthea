using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
using Newtonsoft.Json;
using scripthea.engineAPI;
using scripthea.options;
using UtilsNS;
using Path = System.IO.Path;

namespace scripthea.SD_params
{
    public static class SDsideComfy
    {        
        public static readonly Dictionary<ParamType, TypeCode> Prm2CodeType = new Dictionary<ParamType, TypeCode> // visual types (ParamType) to basuc types (TypeCode) as output
        {
            { ParamType.None, TypeCode.Empty}, // for the error msg
            { ParamType.Bool, TypeCode.Boolean},
            { ParamType.Int, TypeCode.Int32},
            { ParamType.Long, TypeCode.Int64},
            { ParamType.Double, TypeCode.Double},
            { ParamType.String, TypeCode.String},
            { ParamType.Filename, TypeCode.String},
            { ParamType.Multiline, TypeCode.String},
            { ParamType.Combo, TypeCode.String},
        };
        public static readonly List<string> comfySamplers = new List<string>
        {
            "euler_ancestral", "euler", "lms", "heun", "heunpp2","dpm_2", "dpm_2_ancestral",
            "dpm_fast", "dpm_adaptive", "dpmpp_2s_ancestral", "dpmpp_sde", "dpmpp_sde_gpu",
            "dpmpp_2m", "dpmpp_2m_sde", "dpmpp_2m_sde_gpu", "dpmpp_3m_sde", "dpmpp_3m_sde_gpu", "ddpm", "lcm",
            "ddim", "uni_pc", "uni_pc_bh2"
        };
                   // , , "seed", "width", "height", "sampler_name", "cfg_scale", "steps", "restore_faces", , "model", "sampler_name", "scheduler"

        public static readonly OrderedDictionary<string, Dictionary<string, object>> iParams = new OrderedDictionary<string, Dictionary<string, object>> // type is the visual
        {
            { "positive", new Dictionary<string, object> { { "type", ParamType.Multiline }, { "title", "Positive prompt" }, { "hidden", true } , {"forgeName", "prompt"} } }, // forgeName only if different
            { "negative", new Dictionary<string, object> { { "type", ParamType.Multiline }, { "title", "Negative prompt" } , { "forgeName", "negative_prompt"} } },
            { "width", new Dictionary<string, object> { { "type", ParamType.Int }, { "title", "Width" }, { "range", "256..2048" } } },
            { "height", new Dictionary<string, object> { { "type", ParamType.Int }, { "title", "Height" }, { "range", "256..2048" } } },
            { "sampler_name", new Dictionary<string, object> { { "type", ParamType.Combo }, { "title", "Sampler name" } , {"items", String.Join(",",comfySamplers.ToArray()) } } },
            { "steps", new Dictionary<string, object> { { "type", ParamType.Int }, { "title", "Steps" }, { "range", "1..150" } } },
            { "seed", new Dictionary<string, object> { { "type", ParamType.Long }, { "title", "Seed" } } },
            { "cfg", new Dictionary<string, object> { { "type", ParamType.Double }, { "title", "Cfg strength" }, { "range", "1..30" } , { "forgeName", "cfg_scale" } } },
            { "denoise", new Dictionary<string, object> { { "type", ParamType.Double }, { "title", "Denoise" }, { "range", "0..1" }, { "forgeName", "denoising_strength" } } },
            { "model", new Dictionary<string, object> { { "type", ParamType.String }, { "title", "Model" } } }
        };
        public static string GetParamFromForge(string forgePrm) // from Forge to Comfy; empty if not found
        {
            foreach (var pair in iParams)
            {
                Dictionary<string, object> dct = (Dictionary<string, object>)pair.Value;
                if (dct.ContainsKey("forgeName")) 
                    if (dct["forgeName"].ToString().Equals(forgePrm)) return pair.Key;
            }
            if (iParams.ContainsKey(forgePrm)) return forgePrm;
            else return "";
        }
        public static string GetParamFromComfy(string comfyPrm) // from Comfy to Forge; empty if not found
        {
            if (!iParams.ContainsKey(comfyPrm)) return "";
            Dictionary<string, object> dct = (Dictionary<string, object>)iParams[comfyPrm];
            if (dct.ContainsKey("forgeName")) return dct["forgeName"].ToString();
            else return comfyPrm;
        }
    }
    /// <summary>
    /// Interaction logic for Comfy_paramsUC.xaml
    /// </summary>
    public partial class Comfy_paramsUC : UserControl, iSDparamsUC
    {
        public Comfy_paramsUC()
        {
            InitializeComponent(); 
        }
        protected bool Locked = false;
        private interfaceAPI iAPI;
        private string APIaddress { get => iAPI.APIaddress; }

        public bool isEnabled
        {
            get => !(sdSetting.sdList is null) && stMain.IsEnabled;
            set { stMain.IsEnabled = value; sdSetting.Status(value ? "enabled" : "disabled"); }
        }
        public SDsettingsUC sdSettingsUC { get => sdSetting; }
        public Dictionary<string, TypeCode> possiblePrms { get; private set; }
        public UserControl userControl { get => this; }
        public event DegunJsonHandler DebugJsonEvent;
        public void OnDebugJson(string msg, string json, bool append)
        {
            DebugJsonEvent?.Invoke(msg, json, append);
        }
        private Options opts; private EditCftmUC editCftm;
        private bool Initialised { get => !(editCftm is null); }
        public void Init(ref Options _opts, ref interfaceAPI _iAPI)
        {
            opts = _opts; iAPI = _iAPI; if (Initialised) return;
            // events
            sdSetting.ActSettingChangeEvent += OnActSettingChange; sdSetting.GetVisualsParamsEvent += OnGetVisualsParams;
            _iAPI.ActivateEvent -= OnActivate; _iAPI.ActivateEvent += OnActivate; IsActiveServer = iAPI.isEnabled;

            editCftm = new EditCftmUC(); editCftm.Init(ref opts);
            GetTemplates(cbTemplates);
            sdSetting.Title = "SD-ComfyUI settings"; sdSetting.Init(ref opts, Path.Combine(Utils.configPath, "Comfy.stts"));
            string teml =  opts.engine.ComfyTemplate;
            if (!File.Exists(Path.Combine(opts.engine.ComfyTemplateFolder,teml)))
            {
                teml = "default_workflow.cftm";
                Utils.log(rtbLog, "Error: problem with template-> " + teml+"| fall back to <default_workflow.cftm>");
            }               
            if (File.Exists(Path.Combine(opts.engine.ComfyTemplateFolder, teml))) 
            { 
                ActiveTemplate = teml; LoadTemplate(ActiveTemplate);
                if (sdSettingsUC.AutoSynch || opts.engine.InitStage == Options.InitStageSet.loading) OnActSettingChange(sdSetting.ActiveSetting);
            }
            else Utils.log(rtbLog, "Error: problem with template-> " + teml);   
            isEnabled = pile.Count > 0; 
            //File.WriteAllText("d:\\defaults.lst", string.Join(",", SDsideComfy.iParams.Keys));
        }
        public void Finish()
        {
            sdSetting.Finish();
            if (opts is null) return;
            opts.engine.ComfyTemplate = ActiveTemplate;
            isEnabled = false;
        }
        public string ActiveTemplate
        {
            get
            {
                if (cbTemplates.SelectedItem is null) return "";
                return cbTemplates.SelectedItem as string;
            }
            set
            {
                if (value is null) { cbTemplates.SelectedIndex = -1; return; }
                if (value == "") { cbTemplates.SelectedIndex = -1; return; }
                foreach (string ss in cbTemplates.Items)
                    if (value.Equals(ss, StringComparison.InvariantCultureIgnoreCase)) 
                    { 
                        cbTemplates.SelectedItem = ss;  // string type item
                        break; 
                    }
            }
        }
        public bool IsTemplateOpen { get => pile.Count > 0; }
        protected OrderedDictionary<string, UniPrmUC> pile = new OrderedDictionary<string, UniPrmUC>();
        public void LoadTemplate(string tmpl) // only filename from 
        {
            try
            {
                Mouse.OverrideCursor = Cursors.Wait;
                if (!editCftm.LoadCftm(tmpl)) { Utils.log(rtbLog, "Error: sintax error in <" + tmpl + "> template"); return; }
                OrderedDictionary<string, Dictionary<string, object>> factors = new OrderedDictionary<string, Dictionary<string, object>>();
                lbFactors.Items.Clear();
                // listbox
                foreach (var prm in SDsideComfy.iParams)
                {
                    if (chkUsedOnly.IsChecked.Value)
                    {
                        if (editCftm.iFactors.ContainsKey(prm.Key))
                        { lbFactors.Items.Add(new ListBoxItem { Content = prm.Key + "->" + prm.Value["type"].ToString(), Foreground = Brushes.Blue }); factors.Add(prm); }
                    }
                    else
                    {
                        if (editCftm.iFactors.ContainsKey(prm.Key)) { lbFactors.Items.Add(new ListBoxItem { Content = prm.Key + "-> " + prm.Value["type"].ToString(), Foreground = Brushes.Blue }); factors.Add(prm); }
                        else lbFactors.Items.Add(new ListBoxItem { Content = prm.Key + "-> " + prm.Value["type"].ToString(), Foreground = Brushes.DimGray });
                    }
                }
                lbFactors.Items.Add(new Separator { Margin = new Thickness(4, 3, 4, 3), HorizontalAlignment = HorizontalAlignment.Stretch, IsHitTestVisible = false, Focusable = false });
                foreach (var prm in editCftm.dFactors)
                {
                    if (factors.ContainsKey(prm.Key)) // remove duplicates
                    {
                        ListBoxItem lbiR = null;
                        foreach (ListBoxItem lbi in lbFactors.Items)
                            if ((lbi.Content as String).StartsWith(prm.Key + "->")) { lbiR = lbi; break; }
                        lbFactors.Items.Remove(lbiR);
                        factors.Remove(prm);
                    }
                    if (chkUsedOnly.IsChecked.Value)
                    {
                        if (editCftm.iFactors.ContainsKey(prm.Key)) { lbFactors.Items.Add(new ListBoxItem { Content = prm.Key + "-> " + prm.Value["type"].ToString(), Foreground = Brushes.LimeGreen }); factors.Add(prm); }
                    }
                    else
                    {
                        if (editCftm.iFactors.ContainsKey(prm.Key)) { lbFactors.Items.Add(new ListBoxItem { Content = prm.Key + "-> " + prm.Value["type"].ToString(), Foreground = Brushes.LimeGreen }); factors.Add(prm); }
                        else lbFactors.Items.Add(new ListBoxItem { Content = prm.Key + "-> " + prm.Value["type"].ToString(), Foreground = Brushes.DimGray });
                    }
                }
                // visualize factors
                stMain.Children.Clear(); pile.Clear(); possiblePrms = new Dictionary<string, TypeCode>();
                foreach (var fct in factors)
                {
                    if (fct.Key.Equals("positive")) continue;
                    if (!Enum.TryParse(fct.Value["type"].ToString(), true, out ParamType pt)) continue;
                    possiblePrms.Add(fct.Key, SDsideComfy.Prm2CodeType[pt]);
                    switch (pt)
                    {
                        case ParamType.Combo:
                            string[] sa = ((string)fct.Value["items"]).Split(',');
                            pile.Add(fct.Key, new UniPrmUC(pt, (string)fct.Value["title"], sa) { Name = "up_" + fct.Key });
                            break;
                        case ParamType.Int:
                        case ParamType.Double:
                            if (fct.Value.ContainsKey("range")) pile.Add(fct.Key, new UniPrmUC(pt, (string)fct.Value["title"], (string)fct.Value["range"]) { Name = "up_" + fct.Key });
                            else pile.Add(fct.Key, new UniPrmUC(pt, (string)fct.Value["title"], null) { Name = "up_" + fct.Key });
                            break;
                        default:
                            pile.Add(fct.Key, new UniPrmUC(pt, (string)fct.Value["title"], null) { Name = "up_" + fct.Key });
                            break;
                    }
                    stMain.Children.Add(pile[fct.Key]);
                }
                pile.Add("comment", new UniPrmUC(ParamType.Multiline, "Comment", null) { Name = "up_comment" }); stMain.Children.Add(pile["comment"]);
                // events
                foreach (var pl in pile)
                    if (pl.Value is UniPrmUC up) up.OnParamChanged += ParamChanged;
                if (sdSetting.chkAutoSynch.IsChecked.Value && IsTemplateOpen) sdSetting.SetActSetting(tmpl);
            }
            finally 
            {
                isEnabled = pile.Count > 0;
                if (isEnabled) opts.engine.ComfyTemplate = tmpl;
                Utils.DelayExec(1000, () => 
                {
                    foreach (var pl in pile)
                        if (pl.Value is UniPrmUC up) up.AdjustWith();
                }); 
                Mouse.OverrideCursor = null; 
            }
        }
        private void ParamChanged(object sender, object value)
        {
            string nm = "";
            if (sender is UniPrmUC up) { nm = up.Name.Substring(3); }
            else return;
            if (sdSetting is null) return;
            if (!isEnabled || Locked) return;
            if (sdSetting.ActiveSetting is null) return;            
            _vPrms = OnGetVisualsParams(); OnDebugJson(">> Comfy parameter change", vPrms.Json, true);
            sdSetting.VisualsChanged(vPrms);
        }
        private bool _IsActiveServer = false;
        public bool IsActiveServer
        {
            get => _IsActiveServer;
            private set 
            { 
                tbActiveServer.Text = "ComfyUI server is " + (value ? "" : "NOT ") + "active"; tbActiveServer.Foreground = value ? Brushes.Green : Brushes.OrangeRed; 
                btnExportParams.IsEnabled = value; _IsActiveServer = value; 
            }
        }
        public void OnActivate(bool oldState, bool newState)
        {
            IsActiveServer = newState;
            if (!oldState && newState) Init(ref opts, ref iAPI);
            if (oldState && !newState) Finish();
        }
        private void GetTemplates(ComboBox cbTmpls)
        {
            List<string> tmpl = new List<string>(); string[] arr = Directory.GetFiles(opts.engine.ComfyTemplateFolder, "*.cftm");
            cbTmpls.Items.Clear();
            foreach (string tm in arr)
                cbTmpls.Items.Add(Path.GetFileName(tm)); // items are strings            
        }
        private SDsetting _vPrms;
        public SDsetting vPrms { get => _vPrms; set { OnActSettingChange(value); } } // in and out visuals
        private void ClearLog() { rtbLog.Document.Blocks.Clear(); }
        public void OnActSettingChange(SDsetting sds) // from setting to visuals; left arrow
        {
            List<string> ep = new List<string>();
            foreach (var pl in pile)
            {
                if (sds.ContainsKey(pl.Key))
                {
                    if (pl.Value is UniPrmUC up) up.QuietSet(sds[pl.Key]);
                    else ep.Add(pl.Key);
                }
                else ep.Add(pl.Key);
            }
            SDsetting sdsW = OnGetVisualsParams();
            sdSetting.CheckDifference(sdsW);
            ClearLog();
            if (ep.Count > 0)
            {
                Utils.log(rtbLog, "> " + ep.Count + " param(s) not found in this setting");
                foreach (string ss in ep) Utils.log(rtbLog, "+ " + ss);
            }
        }
        public SDsetting OnGetVisualsParams() // from visuals to setting (return); right arrow 
        {
            SDsetting sds = new SDsetting();
            if (pile.Count == 0) return null;
            foreach (var pl in pile)
            {
                if (pl.Value is UniPrmUC up)
                {
                    sds.Add(pl.Key, up.Value);
                }                       
            }
            return new SDsetting(sds);
        }
        private void btnEditTmpl_Click(object sender, RoutedEventArgs e)
        {
            var win = new Window
            {
                Title = "Template",
                Width = 1000,
                Height = System.Windows.Forms.Screen.PrimaryScreen.Bounds.Height*0.6,
                Owner = Application.Current.MainWindow,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = editCftm
            };
            if (cbTemplates.SelectedItem is null) return;
            editCftm.LoadCftm(ActiveTemplate);
            bool? rslt = win.ShowDialog();
            if ((bool)rslt) // load if saved
            {
                string fn = Path.GetFileName(editCftm.filepath);
                LoadTemplate(fn);
                GetTemplates(cbTemplates);
                cbTemplates.Text = fn;
            }
        }
        private void btnLoadTmpl_Click(object sender, RoutedEventArgs e)
        {
            LoadTemplate(ActiveTemplate);
        }
        private void btnExportParams_Click(object sender, RoutedEventArgs e)
        {
            rtbLog.Document.Blocks.Clear();
            SDsetting sds = OnGetVisualsParams(); sds.Remove("comment");
            string[] sa = JsonConvert.SerializeObject(sds, Formatting.Indented).Split('\r');
            foreach (string ss in sa) Utils.log(rtbLog, ss);
        }
        //ppppppppppppppppppppppppppppppppppppppppppppppppppppppppppp
        public dynamic get(string prmName)
        {
            SDsetting sds = OnGetVisualsParams(); 
            if (sds.ContainsKey(prmName)) return sds[prmName]; // get
            else return null;
        }
        public bool set(string prmName, dynamic prmValue)
        {
            SDsetting sds = OnGetVisualsParams(); // get
            if (sds.ContainsKey(prmName)) sds[prmName] = prmValue; // change
            else return false;
            OnActSettingChange(sds); // set
            return true;
        }
        public List<Tuple<string, string>> HelpList()
        {
            List<Tuple<string, string>> ls = new List<Tuple<string, string>>();
            void AddTuple(string item1, string items2)
            {
                ls.Add(new Tuple<string, string>(item1, items2));
            }
            AddTuple("get(string prmName)", "Get SD parameter value");            
            AddTuple("set(string prmName, dynamic prmValue)", "Set SD parameter value");
            if (possiblePrms is null) return ls;
            List<string> lt = new List<string>();
            foreach (var pp in possiblePrms)
            {
                if (pp.Key.Equals("prompt") || pp.Key.Equals("comment")) continue;
                lt.Add("   " + pp.Key + ": " + pp.Value.ToString());
            }
            AddTuple("   Possible parameter names and types are:", string.Join("\r", lt));
            return ls;
        }
    }
}
