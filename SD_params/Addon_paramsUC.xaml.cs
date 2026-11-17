using scripthea.engineAPI;
using scripthea.options;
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
using UtilsNS;
using Path = System.IO.Path;
using Newtonsoft.Json;

namespace scripthea.SD_params
{
    /// <summary>
    /// Interaction logic for Addon_paramsUC.xaml
    /// </summary>
    public partial class Addon_paramsUC : UserControl, iSDparamsUC
    {
        public Addon_paramsUC()
        {
            InitializeComponent();
        }
        protected bool Locked = false;
        public bool isEnabled
        {
            get => !(sdSetting.sdList is null) && stMain.IsEnabled;
            set { stMain.IsEnabled = value; sdSetting.Status(value ? "enabled" : "disabled"); }
        }
        protected string addon_prms_path { get => Path.Combine(Utils.configPath, "Addon.prms"); }
        public Dictionary<string, object> Header { get; private set; }
        public SDsettingsUC sdSettingsUC { get => sdSetting; }
        public UserControl userControl { get => this; }
        public event DegunJsonHandler DebugJsonEvent;
        public void OnDebugJson(string msg, string json, bool append)
        {
            DebugJsonEvent?.Invoke(msg, json, append);
        }        
        private Options opts; private interfaceAPI iAPI;
        public void Init(ref Options _opts, ref interfaceAPI _iAPI)
        {
            opts = _opts; iAPI = _iAPI;
            sdSetting.Title = "Addon settings"; LoadParams();
            sdSetting.ActSettingChangeEvent += OnActSettingChange; sdSetting.GetVisualsParamsEvent += OnGetVisualsParams; // linked be4 init            
            sdSetting.Init(ref opts, Path.Combine(Utils.configPath, "Addon.stts"));
            _iAPI.ActivateEvent -= OnActivate; _iAPI.ActivateEvent += OnActivate;
            // events
            //File.WriteAllText("d:\\defaults.lst", string.Join(",", SDsideComfy.iParams.Keys));
            OnActSettingChange(sdSetting.ActiveSetting); Initialised = true; 
            isEnabled = true;
        }
        public void Finish()
        {
            sdSetting.Finish();
            isEnabled = false;
        }
        public void OnActivate(bool oldState, bool newState)
        {
            if (!oldState && newState) Init(ref opts, ref iAPI);
            if (oldState && !newState) Finish();
        }
        private SDsetting _vPrms;
        public SDsetting vPrms { get => _vPrms; set { OnActSettingChange(value); } } // in and out visuals
        public bool Initialised { get; private set; } = false;
        public Dictionary<string, TypeCode> possiblePrms { get; private set; }
        private void ClearLog() { rtbLog.Document.Blocks.Clear(); }
        public void OnActSettingChange(SDsetting sds) // from setting to visuals; left arrow
        {
            if (sds is null) { Utils.log(rtbLog, "Error: empty setting"); return; }
            List<string> ep = new List<string>(); // extra (non-show) params
            foreach (var pl in pile)
            {
                if (sds.ContainsKey(pl.Key))
                {
                    if (pl.Value is UniPrmUC up) up.QuietSet(sds[pl.Key]);
                    else ep.Add(pl.Key);
                }
                else ep.Add(pl.Key);
            }
            SDsetting sdt = OnGetVisualsParams();
            sdSetting.CheckDifference(sdt);
            ClearLog();
            if (ep.Count > 0)
            { 
                Utils.log(rtbLog, "> " + ep.Count + " param(s) not found in this setting");
                foreach (string ss in ep) Utils.log(rtbLog, "+ " + ss);
            }
        }
        public SDsetting OnGetVisualsParams() // from visuals to setting (in return value); right arrow 
        {
            //if (!isEnabled) return null;
            SDsetting sds = new SDsetting();
            if (pile.Count == 0) return null;
            foreach (var pl in pile)
            {
                if (pl.Value is UniPrmUC up) sds.Add(pl.Key, up.Value);
            }
            return new SDsetting(sds);
        }
        protected OrderedDictionary<string, Dictionary<string, object>> factors;
        public OrderedDictionary<string, Dictionary<string, object>> LoadUserParams(string filename) // null if error
        {
            factors = new OrderedDictionary<string, Dictionary<string, object>>();
            List<string> ls = Utils.readList(filename, false);
            if (ls is null) return null;
            foreach (string factorStr in ls)
            {
                if (factorStr.StartsWith("##")) continue;
                if (factorStr.StartsWith("#")) { Header = JsonConvert.DeserializeObject<Dictionary<string, object>>(factorStr.TrimStart('#')); continue; }
                string[] fs = factorStr.Trim().Split('=');
                if (fs.Length == 0) return null;
                if (!Utils.IsValidVarName(fs[0])) return null;
                if (fs.Length == 1) // default type -> string
                {
                    factors.Add(fs[0], new Dictionary<string, object> { { "type", ParamType.String }, { "title", fs[0] } });
                    continue;
                }
                // if (sa.Length.Equals(1)) { Add(sa[0], new SDsetting(new Dictionary<string, object> { { "type", ParamType.String }, { "title", sa[0] } } )); continue; }
                if (fs.Length != 2) return null;
                if (!VisualHelper.TryDeserialize<Dictionary<string, object>>(fs[1], out Dictionary<string, object> dct)) return null;
                if (!dct.ContainsKey("type")) return null;
                if (!Enum.TryParse(dct["type"].ToString(), false, out ParamType resultType)) return null;
                if (!dct.ContainsKey("title")) dct["title"] = fs[0];
                factors.Add(fs[0], dct);
            }
            return factors;
        }
        protected OrderedDictionary<string, UniPrmUC> pile = new OrderedDictionary<string, UniPrmUC>();
        public OrderedDictionary<string, Dictionary<string, object>> LoadParams()
        {
            factors = null; lbFactors.Items.Clear();            
            if (File.Exists(addon_prms_path)) 
            {
                if (LoadUserParams(addon_prms_path) is null)
                    { factors =  SDsideComfy.iParams; opts.Log("Error: Syntax error in Addon_params.cfg; assuming defasult set of params "); } // failsafe
            } 
            else factors = SDsideComfy.iParams; // if Addon_params file is missing or not valid; assume Comfy params
            if (factors == SDsideComfy.iParams) lbParams.Content = "Parameters (internal)";
            else lbParams.Content = "Parameters (external - Addon.prms)";
            if (factors.ContainsKey("positive"))
            {
                factors["prompt"] = factors["positive"]; factors.Remove("positive");
            }
            ListBoxItem lbi; 
            foreach (var fct in factors) // feed list
            {
                lbi = new ListBoxItem() { Content = fct.Key + "-> " + fct.Value["type"].ToString() };
                if (fct.Key.Equals("prompt")) lbi = new ListBoxItem() { Content = fct.Key + "-> " + fct.Value["type"].ToString(), FontFamily = new FontFamily("Segoe UI Semibold"), Foreground = Brushes.DarkGray };
                lbFactors.Items.Add(lbi);
            }
            stMain.Children.Clear(); pile.Clear();
            foreach (var fct in factors) // feed stack
            {
                if (fct.Key.Equals("prompt")) continue;
                if (!Enum.TryParse(fct.Value["type"].ToString(), true, out ParamType pt)) continue;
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
            {
                if (pl.Value is UniPrmUC up) up.OnParamChanged += ParamChanged;
            }
            isEnabled = pile.Count > 0;
            return factors;
        }
        private void ParamChanged(object sender, object value)
        {
            string nm = "";
            if (sender is UniPrmUC up) { nm = up.Name.Substring(3); }
            else return;
            if (sdSetting is null || opts is null) return;
            if (sdSetting.ActiveSetting is null) return;
            if (!isEnabled || Locked || opts.engine.InitStage.Equals(Options.InitStageSet.loading) || !Initialised) return;
            _vPrms = OnGetVisualsParams(); OnDebugJson(">> Addon parameter change", _vPrms.Json, true);
            sdSetting.VisualsChanged(vPrms);
        }
        private void btnExportParams_Click(object sender, RoutedEventArgs e)
        {
            rtbLog.Document.Blocks.Clear();
            SDsetting sds = OnGetVisualsParams(); sds.Remove("comment");
            string[] sa = JsonConvert.SerializeObject(sds, Formatting.Indented).Split('\r');
            foreach (string ss in sa) Utils.log(rtbLog, ss);
        }
        //ppppppppppppppppppppppppppppppppppppppppppppppppppppppp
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
