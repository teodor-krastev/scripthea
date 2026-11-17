using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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
using scripthea.viewer;
using scripthea.visualComps;
using UtilsNS;
using Path = System.IO.Path;

namespace scripthea.SD_params
{
    public static class SDsideForge
    {
        //public static bool A1111 = true;
        // possible parameters for A1111 and internally
        public static readonly Dictionary<string, TypeCode> possParams = new Dictionary<string, TypeCode> // Value is obj.GetType().Name
        {   {"prompt", TypeCode.String }, {"negative_prompt", TypeCode.String }, {"seed", TypeCode.Int64 }, {"width", TypeCode.Int32 }, {"height", TypeCode.Int32 },
            {"sampler_name", TypeCode.String }, {"cfg_scale", TypeCode.Double }, {"steps", TypeCode.Int32 }, {"batch_size", TypeCode.Int32 }, {"restore_faces", TypeCode.Boolean },
            {"model", TypeCode.String }, {"denoising_strength", TypeCode.Double }, {"scheduler", TypeCode.String }, {"n_iter", TypeCode.Int32 }, {"tiling", TypeCode.Boolean }, 
            
            {"enable_hr", TypeCode.Boolean }, {"hr_sampler_name", TypeCode.String }, {"hr_prompt", TypeCode.String }, {"hr_negative_prompt", TypeCode.String }, {"hr_upscaler", TypeCode.String },            
            {"hr_scale", TypeCode.Double }, {"hr_second_pass_steps", TypeCode.Int32 }, {"hr_scheduler", TypeCode.String }
        };
        public static readonly Dictionary<string, TypeCode> myParams = new Dictionary<string, TypeCode>
        { {"sd_model_hash", TypeCode.String },  {"job_timestamp", TypeCode.String }, {"comment", TypeCode.String } };
        // working parameters -> types from possParams
        public static readonly List<string> visParams = new List<string> // only to be excluded from Extra list       
        {
            "prompt", "negative_prompt", "seed", "width", "height", "sampler_name", "cfg_scale", "steps", "restore_faces", "denoising_strength", "model", "sampler_name", "scheduler"
        };            
    }    
    public class ExtraParamItem : INotifyPropertyChanged
    {
        private string parameter;
        private string value;
        public string Parameter
        {
            get => parameter;
            set { if (parameter != value) { parameter = value; OnPropertyChanged(); } }
        }
        public string StripedParam
        {
            get
            {
                string[] sa = parameter.Split('[');
                if (sa.Length != 2) return "";
                return sa[0].Trim();
            }
        }
        public TypeCode TypeParam
        {
            get
            {
                string[] sa = parameter.Split('[');
                if (sa.Length != 2) return TypeCode.Empty;
                if (Enum.TryParse(sa[1].Trim(']'), true, out TypeCode typeCode))  return typeCode;
                return TypeCode.Empty;
            }
        }
        public string Value
        {
            get => value;
            set { if (this.value != value) { this.value = value; OnPropertyChanged(); } }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke( this, new PropertyChangedEventArgs(propertyName));
        }
    }
    /// <summary>
    /// Interaction logic for Forge_paramsUC.xaml
    /// </summary>
    public partial class Forge_paramsUC : UserControl, iSDparamsUC
    {
        public Forge_paramsUC()
        {
            InitializeComponent();
            DataContext = this;
        }
        private interfaceAPI iAPI;
        private string APIaddress { get => iAPI.APIaddress; }
        private ForgeApiStatus status = null;
        private bool locked = false; // lock params from visuals
        public bool isEnabled
        {
            get => !(sdSetting.sdList is null) && stMain.IsEnabled;
            set { stMain.IsEnabled = value; sdSetting.Status(value ? "enabled" : "disabled"); }
        }
        public SDsettingsUC sdSettingsUC { get => sdSetting; }
        public Dictionary<string, TypeCode> possiblePrms 
        { 
            get
            {
                Dictionary<string, TypeCode> dct = new Dictionary<string, TypeCode>(SDsideForge.possParams);
                foreach (ExtraParamItem epi in ExtraParams)
                {
                    if (epi.Value.Trim() != "")
                        dct.Add(epi.StripedParam, epi.TypeParam);
                }
                return dct;
            } 
        }
        public UserControl userControl { get => this; }
        public event DegunJsonHandler DebugJsonEvent;
        public void OnDebugJson(string msg, string json, bool append)
        {
            DebugJsonEvent?.Invoke(msg, json, append);
        }
        public ObservableCollection<ExtraParamItem> ExtraParams { get;  } = new ObservableCollection<ExtraParamItem>();      
        protected Options opts;

        public void Init(ref Options _opts, ref interfaceAPI _iAPI)
        {
            opts = _opts; iAPI = _iAPI; 
            _iAPI.ActivateEvent -= OnActivate; _iAPI.ActivateEvent += OnActivate;  
            IsActiveServer = iAPI.isEnabled; 

            if (IsActiveServer) FollowStatus(); 

            if (locked) { locked = false; return; }
            if (sdSetting.sdList is null) // only the first time to Init 
            {
                // templates
                // visual arrangments
                nsWidth.Init("Width", 512, 64, 2048, 10); nsWidth.lbTitle.Foreground = chkKeepRatio.Foreground;
                nsHeight.Init("Height", 512, 64, 2048, 10); nsHeight.lbTitle.Foreground = chkKeepRatio.Foreground;
                nsSamplingSteps.Init("Sample.steps", 20, 1, 150, 1); nsCFGscale.Init("CFG.scale", 7, 1, 30, 0.1); nsDenoise.Init("Denoise", 1, 0, 1, 0.01);

                // sd settings
                sdSetting.Init(ref opts, Path.Combine(Utils.configPath, "Forge.stts")); sdSetting.Title = "SD-A1111/Forge settings";
                if (IsActiveServer && sdSetting.AutoSynch) vPrms = new SDsetting(sdSetting.ActiveSetting);

                // events
                nsWidth.OnValueChanged += new NumericSliderUC.ValueChangedHandler(SizeAdjust); nsHeight.OnValueChanged += new NumericSliderUC.ValueChangedHandler(SizeAdjust);
                nsSamplingSteps.dblBox.OnValueChanged += new RoutedEventHandler(visual2prms);
                nsCFGscale.OnValueChanged += new DoubleSliderUC.ValueChangedHandler(CfgAdjust); nsDenoise.OnValueChanged += new DoubleSliderUC.ValueChangedHandler(CfgAdjust);
            }
            isEnabled = IsActiveServer;
        }
        public bool FollowStatus() 
        {
            if (!(APIaddress is null) && IsActiveServer) status = ReadForgeStatus(APIaddress);
            else status = null;
            cbSampler.Items.Clear();
            if (status != null)
            {
                cbSampler.Items.Clear();
                foreach (SdSamplerInfo si in status.Samplers)
                {
                    FontFamily fm;
                    /*if (SDsideComfy.FindMatch(ss, A1111, false) != "") fm = new System.Windows.Media.FontFamily("Segoe UI Semibold");
                    else */fm = new System.Windows.Media.FontFamily("Segoe UI");

                    cbSampler.Items.Add(new ComboBoxItem() { Content = si.Name, FontFamily = fm });
                }
                cbScheduler.Items.Clear(); 
                foreach (string ss in status.Schedulers)
                {
                    FontFamily fm;
                    /*if (SDsideComfy.FindMatch(ss, A1111, false) != "") fm = new System.Windows.Media.FontFamily("Segoe UI Semibold");
                    else */
                    fm = new System.Windows.Media.FontFamily("Segoe UI");
                    cbScheduler.Items.Add(new ComboBoxItem() { Content = ss, FontFamily = fm });
                    bool found = false;
                    foreach (ComboBoxItem ci in cbScheduler.Items)
                        found |= (ci.Content.ToString().Equals("automatic", StringComparison.InvariantCultureIgnoreCase));
                    if (!found) cbScheduler.Items.Insert(0, new ComboBoxItem() { Content = "automatic" });
                }
                cbModel.Items.Clear();
                List<string> models = new List<string>();
                foreach (SdModelInfo mi in status.Models) models.Add(mi.ModelName);
                models.Sort();
                foreach(string ss in models)
                {
                    FontFamily fm;
                    /*if (SDsideComfy.FindMatch(ss, A1111, false) != "") fm = new System.Windows.Media.FontFamily("Segoe UI Semibold");
                    else */
                    fm = new System.Windows.Media.FontFamily("Segoe UI");

                    cbModel.Items.Add(new ComboBoxItem() { Content =ss, FontFamily = fm });
                }
                // Utils.writeList("D:ParamsList.txt", new List<string>(status.Txt2ImgFields));
                ExtraParams.Clear();
                foreach (string tif in status.Txt2ImgFields)
                {
                    if (SDsideForge.visParams.Contains(tif) || SDsideForge.myParams.ContainsKey(tif)) continue;
                    if (SDsideForge.possParams.ContainsKey(tif))
                    {
                        ExtraParamItem epi = new ExtraParamItem { Parameter = tif + " [" + SDsideForge.possParams[tif] + "]", Value = "" };
                        epi.PropertyChanged += ExtraParamChanged;
                        ExtraParams.Add(epi);
                    }                       
                }
                sdSetting.ActSettingChangeEvent += OnActSettingChange; sdSetting.GetVisualsParamsEvent += OnGetVisualsParams;
            }
            isEnabled = true;
            if (status != null && sdSetting.ActiveSetting != null && sdSetting.AutoSynch) { OnActSettingChange(sdSetting.ActiveSetting); return true; }// update visual from setting/prms
            else return false;
        }
        public void Finish()
        {
            status = null; isEnabled = false;
            if (opts is null) return;
            sdSetting.Finish(); // save sdList
        }
        private void ClearLog() { rtbLog.Document.Blocks.Clear(); }
        private void Log(string txt) { if (rtbLog is null) opts.Log(txt); else Utils.log(rtbLog, txt); }
        public void OnActSettingChange(SDsetting sds) // from setting to visuals; left arrow
        {
            vPrms = sds;
            sdSetting.CheckDifference(OnGetVisualsParams());
        }
        public SDsetting OnGetVisualsParams() // from visuals to setting (in return value); right arrow 
        {
            //if (opts)
            visual2prms(null, null);                           
            return new SDsetting(_vPrms);
        }
        private bool _IsActiveServer = false;
        public bool IsActiveServer 
        { 
            get => _IsActiveServer;
            private set 
            { 
                tbActiveServer.Text = "A1111/Forge server is " + (value ? "" : "NOT ") + "active"; tbActiveServer.Foreground = value ? Brushes.Green : Brushes.OrangeRed;
                btnExportParams.IsEnabled = value; _IsActiveServer = value; 
            }
        }
        public void OnActivate(bool oldState, bool newState)
        {
            IsActiveServer = newState;
            if (!oldState && newState) 
            {
                int k = 0;
                while (status is null && k < 5) { Utils.Sleep(1000); k++; FollowStatus(); }
                if (k > 4) opts.Log("Error: no server found");
            }
            if (oldState && !newState) Finish();
        }
        protected ForgeApiStatus ReadForgeStatus(string _APIaddress)
        {
            ForgeAPIclient sd = new ForgeAPIclient(_APIaddress); ForgeApiStatus stt = null;
            /*try
            {
                stt = sd.ReadStatusAsync().GetAwaiter().GetResult();
            }
            catch
            {
                opts.Log("Error: no server found"); return null;
            }*/           
            Task task = Task.Run(async () =>
            {
                stt = await sd.ReadStatusAsync();
            });
            try
            {
                task.Wait(5000);
            }
            catch (Exception e) { return null; } // server is not there
            return stt;
        }
        
        private SDsetting _vPrms;
        public SDsetting vPrms
        {
            get
            {
                return _vPrms; 
            }
            set // prms2visualOn
            {
                if (value is null || status is null) return;
                locked = true;
                if (value.ContainsKey("negative_prompt")) tbNegativePrompt.Text = Convert.ToString(value["negative_prompt"]);
                if (value.ContainsKey("width")) nsWidth.Value = Convert.ToInt32(value["width"]);
                if (value.ContainsKey("height")) nsHeight.Value = Convert.ToInt32(value["height"]);
                if (value.ContainsKey("seed"))
                {
                    long li = Convert.ToInt64(value["seed"]);
                    if (li == 0) li = -1; 
                    tbSeed.Text = Convert.ToString(li);
                }
                if (value.ContainsKey("restore_faces")) chkRestoreFaces.IsChecked = Convert.ToBoolean(value["restore_faces"]);
                if (value.ContainsKey("sampler_name"))
                {
                    string sn = Convert.ToString(value["sampler_name"]);
                    if (!VisualHelper.SelectItemInCombo(cbSampler, sn)) { Log("Error[555]: sampler_name ("+sn+") - not found"); sn = ""; }
                    if (sn != "") value["sampler_name"] = sn;
                }
                if (value.ContainsKey("scheduler"))
                {
                    string sn = Convert.ToString(value["scheduler"]);                    
                    if (!VisualHelper.SelectItemInCombo(cbScheduler, sn)) { Log("Error[556]: scheduler  (" + sn + ") - not found"); sn = ""; }
                    if (sn != "") value["scheduler"] = sn;
                }
                if (value.ContainsKey("steps")) nsSamplingSteps.Value = Convert.ToInt32(value["steps"]);
                if (value.ContainsKey("cfg_scale")) nsCFGscale.Value = Convert.ToDouble(value["cfg_scale"]);
                if (value.ContainsKey("denoising_strength")) nsDenoise.Value = Convert.ToDouble(value["denoising_strength"]);
                if (value.ContainsKey("model"))
                {
                    string sn = Convert.ToString(value["model"]);
                    if (!VisualHelper.SelectItemInCombo(cbModel, sn)) { Log("Error[557]: model (" + sn + ") - not found"); sn = ""; }
                    if (sn != "") value["model"] = sn;
                }
                if (value.ContainsKey("comment")) tbComment.Text = Convert.ToString(value["comment"]);
                // extra
                foreach (ExtraParamItem epi in ExtraParams)
                {
                    if (value.ContainsKey(epi.StripedParam)) epi.Value = Convert.ToString(value[epi.StripedParam]).Trim();
                    else epi.Value = "";
                }
                _vPrms = new SDsetting(value);
                locked = false;
            }
        }
        /*public void ImportImageInfo(string json, SolidColorBrush clr = null)
        {
            if (ActiveSetting is null) return;
            ActiveSetting.GetFromImageInfo(new ImageInfo(json));
            vPrms = ActiveSetting;
        }*/        
        protected void SizeAdjust(object sender, double value)
        {
            if (locked) return;
            if (chkKeepRatio.IsChecked.Value && WxHratio > 0)
            {
                bool bb = locked;
                locked = true;
                if (sender == nsWidth) nsHeight.Value = Convert.ToInt32(nsWidth.Value / WxHratio);
                if (sender == nsHeight) nsWidth.Value = Convert.ToInt32(nsHeight.Value * WxHratio);
                locked = bb;
            }
            visual2prms(sender, null);
        }
        protected void CfgAdjust(object sender, double value)
        {
            visual2prms(sender, null); 
        }
        protected SDsetting visual2prms()
        {
            visual2prms(null, null);
            return _vPrms;
        }
        protected void visual2prms(object sender, RoutedEventArgs e) // live update
        {
            if (locked || chkRestoreFaces is null || status is null) return;
            if (_vPrms is null) _vPrms = new SDsetting();
            _vPrms["negative_prompt"] = tbNegativePrompt.Text; 
            _vPrms["steps"] = nsSamplingSteps.Value;
            _vPrms["width"] = nsWidth.Value; _vPrms["height"] = nsHeight.Value;
            _vPrms["restore_faces"] = chkRestoreFaces.IsChecked.Value;
            if (long.TryParse(tbSeed.Text, out long li))
            {
                if (li == 0) li = -1; 
                _vPrms["seed"] = li;
            }
            if (cbSampler.Items.Count > 0)
            {
                if (cbSampler.SelectedIndex == -1) cbSampler.SelectedIndex = 0;
                string sampler = (cbSampler.SelectedItem as ComboBoxItem).Content as string;
                _vPrms["sampler_name"] = sampler.Trim(); // vPrms.sampler is current syntax                
            }
            if (cbScheduler.Items.Count > 0)
            {
                if (cbScheduler.SelectedIndex == -1) cbScheduler.SelectedIndex = 0;
                string scheduler = (cbScheduler.SelectedItem as ComboBoxItem).Content as string;
                _vPrms["scheduler"] = scheduler.Trim(); // vPrms.sampler is current syntax                
            }
            _vPrms["cfg_scale"] = nsCFGscale.Value;
            _vPrms["denoising_strength"] = nsDenoise.Value;
            if (cbModel.Items.Count > 0 && cbModel.SelectedIndex > -1)
            {
                if (cbModel.SelectedIndex == -1) cbModel.SelectedIndex = 0; // default (dodgy)
                string model = (cbModel.SelectedItem as ComboBoxItem).Content as string;
                _vPrms["model"] = model.Trim(); // vPrms.sampler is current syntax                
            }
            //else { _vPrms["model"] = ""; opts.Log("Warning: model unknown"); }
            _vPrms["comment"] = tbComment.Text;
            // extra
            foreach (ExtraParamItem epi in ExtraParams)
            {
                if (epi.Value.Trim() == "") _vPrms.Remove(epi.StripedParam);
                else _vPrms[epi.StripedParam] = Convert.ChangeType(epi.Value, SDsideForge.possParams[epi.StripedParam]);
            }
            sdSetting.VisualsChanged(_vPrms);
            OnDebugJson(">> Visual to parameter (visual2param)", _vPrms.Json, true);
        }
        private void tbNegativePrompt_TextChanged(object sender, TextChangedEventArgs e) // & seed
        {
            visual2prms(sender, e);
        }
        private void cbSampler_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            visual2prms(sender, e);
        }
        private void chkRestoreFaces_Checked(object sender, RoutedEventArgs e)
        {
            visual2prms(sender, e);
        }
        protected double WxHratio;
        private void chkKeepRatio_Checked(object sender, RoutedEventArgs e)
        {
            WxHratio = chkKeepRatio.IsChecked.Value ? (double)nsWidth.Value / (double)nsHeight.Value : -1;
        }
        private void UserControl_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            dgExtra.Width = colTable.ActualWidth; // dgExtra.Height = ActualHeight - grpSDsettings.ActualHeight;
        }
        protected void ExtraParamChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ExtraParamItem.Value)) return;
            visual2prms(sender, null);           
        }
        private void btnExportParams_Click(object sender, RoutedEventArgs e)
        {
            rtbLog.Document.Blocks.Clear();
            SDsetting sds = visual2prms(); sds.Remove("comment");
            string[] sa = JsonConvert.SerializeObject(sds, Formatting.Indented).Split('\r');
            foreach (string ss in sa) Log(ss);
        }
        //ppppppppppppppppppppppppppppppppppppppppppppppppppppppppppp
        public dynamic get(string prmName)
        {
            SDsetting sds = visual2prms(); // get whole
            if (sds.ContainsKey(prmName)) return sds[prmName]; // prmName
            else return null;
        }
        public bool set(string prmName, dynamic prmValue)
        {
            SDsetting sds = visual2prms(); // get whole
            if (sds.ContainsKey(prmName)) sds[prmName] = prmValue; // change prmName
            else return false;
            vPrms = sds; // set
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
                lt.Add("   "+pp.Key+": "+pp.Value.ToString());
            }
            AddTuple("   Possible parameter names and types are:", string.Join("\r", lt));
            return ls;
        }

    }
}
