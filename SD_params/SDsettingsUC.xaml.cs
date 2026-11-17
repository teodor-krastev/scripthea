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
using scripthea.options;
using scripthea.viewer;
using UtilsNS;
using Path = System.IO.Path;

namespace scripthea.SD_params
{
    public class SDsetting : Dictionary<string, object>
    {
        public SDsetting() { }
        public SDsetting(Dictionary<string, object> inDict) { GetFromDict(inDict); }
        public void GetFromDict(Dictionary<string, object> inDict)
        {
            if (Utils.isNull(inDict)) return;
            this.Clear();
            foreach (var pair in inDict) // validation
                this.Add(pair.Key, pair.Value);
        }
        public void GetImageInfo2Forge(ImageInfo ii) // forge specific
        {
            if (Utils.isNull(ii)) return;
            this["prompt"] = ii.prompt; this["negative_prompt"] = ii.negative_prompt; this["comment"] = ii.history;
            this["width"] = ii.width; this["height"] = ii.height;
            this["sampler_name"] = ii.sampler_name; this["restore_faces"] = ii.restore_faces; this["seed"] = ii.seed;
            this["steps"] = ii.steps; this["cfg_scale"] = ii.cfg_scale; this["model"] = ii.model; this["denoising_strength"] = ii.denoising_strength;
        }
        public void GetImageInfo2Comfy(ImageInfo ii) // comfy specific, maybe used in addon if dafault params
        {
            if (Utils.isNull(ii)) return;
            this["positive"] = ii.prompt; this["negative"] = ii.negative_prompt; this["comment"] = ii.history;
            this["width"] = ii.width; this["height"] = ii.height; this["seed"] = ii.seed; 
            this["sampler_name"] = ii.sampler_name; this["denoise"] = ii.denoising_strength;
            this["steps"] = ii.steps; this["cfg"] = ii.cfg_scale; this["model"] = ii.model; 
        }
        public SDsetting Clone()
        {
            return new SDsetting(this);
        }
        public string Json { get => JsonConvert.SerializeObject(this); set { GetFromDict(JsonConvert.DeserializeObject<Dictionary<string, object>>(value)); } }
    }
    public class SDlist : Dictionary<string, SDsetting> // change to ordered dictionary later
    {
        public string filename { get; private set; }
        public Dictionary<string, object> Header { get; private set; }
        protected Options opts;
        public SDlist(ref Options _opts, string fn)
        {
            opts = _opts; filename = (File.Exists(fn)) ? fn : ""; List<string> ls = null; 
            if (filename == "")
            {
                opts.Log("Error: file <" + fn + "> is missing");
                ls = new List<string>() { @"default={""negative"":"" "",""width"":512,""height"":512,""sampler_name"":""euler"",""cfg"":2.2,""steps"":11,""denoise"":0.5,""model"":"" "",""comment"":""some comment""}" };
            }
            else
            {
                ls = Utils.readList(filename, false);
                if (ls is null) return;
            }
            foreach (string ss in ls)
            {
                if (ss.StartsWith("##")) continue;
                if (ss.StartsWith("#")) { Header = JsonConvert.DeserializeObject<Dictionary<string, object>>(ss.TrimStart('#')); continue; }
                string[] sa = ss.Split('=');
                if (sa.Length.Equals(2)) { Add(sa[0], new SDsetting(JsonConvert.DeserializeObject<Dictionary<string, object>>(sa[1]))); continue; }
                throw new Exception("file <" + filename + "> wrong format");
            }
        }
        public int UpdateCombo(string LastSetting, ComboBox cb) // settings combo 
        {
            cb.Items.Clear(); cb.SelectedIndex = -1;
            foreach (var pair in this)
            {
                ComboBoxItem cbi = new ComboBoxItem() { Content = pair.Key };
                cb.Items.Add(cbi);
                if (LastSetting != null)
                    if (LastSetting.Equals(pair.Key)) cb.SelectedItem = cbi;
            }
            if (cb.SelectedIndex == -1) cb.SelectedIndex = 0;
            return cb.SelectedIndex;
        }
        public void Save()
        {
            List<string> ls = new List<string>();
            string webui = opts is null ? "unknown" : opts.engine.API;
            ls.Add("#{\"ImageGenerator\":\"StableDiffusion\",\"webui\":\"" + webui + "\",\"application\":\"Scripthea " + Utils.getAppFileVersion + "\"}");
            foreach (var pair in this)
                ls.Add(pair.Key + "=" + JsonConvert.SerializeObject(pair.Value, Formatting.None));
            Utils.writeList(filename, ls);
        }
    }
    /// <summary>
    /// Interaction logic for SDsettingsUC.xaml
    /// </summary>
    public partial class SDsettingsUC : UserControl
    {
        public SDsettingsUC()
        {
            InitializeComponent();
        }
        public bool isEnabled { get => !(sdList is null); }
        public bool Locked { get; set; } = true; // only from settings to visuals
        public string filename { get => sdList?.filename; }
        public SDlist sdList; protected Options opts;
        public bool HideAutoSynch 
        { get => chkAutoSynch.Visibility.Equals(Visibility.Visible); }
        public void Init(ref Options _opts, string _filename)
        {
            opts = _opts; sdList = new SDlist(ref opts, _filename);
            switch (opts.engine.engineType)
            {
                case EngineType.forge: ActiveSettingName = opts.engine.LastForgeSetting;
                    break;
                case EngineType.comfy: ActiveSettingName = opts.engine.LastComfySetting;
                    break;
                case EngineType.addon:  ActiveSettingName = opts.engine.LastAddonSetting;
                    break;
            }
            int k = sdList.UpdateCombo(ActiveSettingName, cbSettings); chkAutoSynch.Visibility = Visibility.Visible;
            switch (opts.engine.engineType)
            {
                case EngineType.forge:
                    if (opts.engine.AutoRefreshForgeSetting) btnSetParams_Click(null, null);
                    chkAutoSynch.IsChecked = opts.engine.AutoRefreshForgeSetting;
                    break;
                case EngineType.comfy:
                    chkAutoSynch.Visibility = Visibility.Collapsed;
                    chkAutoSynch.IsChecked = opts.engine.AutoRefreshComfySetting = false; 
                    //if (opts.engine.AutoRefreshComfySetting) btnSetParams_Click(null, null);
                    break;
                case EngineType.addon:
                    if (opts.engine.AutoRefreshAddonSetting) btnSetParams_Click(null, null);
                    chkAutoSynch.IsChecked = opts.engine.AutoRefreshAddonSetting;
                    break;
            }           
        }
        public void Finish()
        {
            if (opts is null) return;
            sdList?.Save();
            switch (opts.engine.engineType)
            {
                case EngineType.forge: opts.engine.LastForgeSetting = ActiveSettingName; opts.engine.AutoRefreshForgeSetting = chkAutoSynch.IsChecked.Value;                  
                    break;
                case EngineType.comfy: opts.engine.LastComfySetting = ActiveSettingName; opts.engine.AutoRefreshComfySetting = chkAutoSynch.IsChecked.Value;
                    break;
                case EngineType.addon: opts.engine.LastAddonSetting = ActiveSettingName; opts.engine.AutoRefreshAddonSetting = chkAutoSynch.IsChecked.Value;
                    break;
            }
        }
        private string _Title;
        public string Title { get => _Title; set { grpSDsettings.Header = value; _Title = value; }  }
        public bool AutoSynch {get => chkAutoSynch.IsChecked.Value; private set { chkAutoSynch.IsChecked = value; } }
        public void Status(string txt) 
        {
            if (opts is null) return;
            if (opts.general.debug) tbStatus.Text = txt; 
        }
        private string ActiveSettingName = "";
        public SDsetting ActiveSetting // not to use while changing selected combo item
        {
            get
            {
                if (!(sdList is null) && !(ActiveSettingName is null)) 
                { 
                    if (sdList.ContainsKey(ActiveSettingName)) return sdList[ActiveSettingName];
                    else return null;
                }
                else {  return null; } //opts.Log("Unknown setting: " + ActiveSettingName);
            }
            set
            {
                if (value is null) return;
                if (sdList.ContainsKey(ActiveSettingName) && !(ActiveSettingName is null)) sdList[ActiveSettingName] = new SDsetting(value);
                else { opts.Log("Unknown setting: " + ActiveSettingName); return; }
            }
        }       
        // in and out visuals
        public delegate SDsetting GetVisualsParamsHandler();
        public event GetVisualsParamsHandler GetVisualsParamsEvent;
        public SDsetting OnGetVisualsParams() // get visuals as SD setting
        {
            return GetVisualsParamsEvent?.Invoke();
        }
        public delegate void SettingChangeHandler(SDsetting sds);
        public event SettingChangeHandler ActSettingChangeEvent;
        public void OnActSettingChange(SDsetting sds) // set visuals from active setting, when ComboBox change (in Auto) OR pushed by btn
        {
            if (Locked) return;
            ActSettingChangeEvent?.Invoke(sds);
        }
        public bool CheckDifference(SDsetting refSDs) // refSDs against the active SDsetting
        {
            if (Utils.isNull(refSDs) || Utils.isNull(ActiveSetting)) return false;
            bool bb = Utils.DictionariesEqual(ActiveSetting, refSDs, false) || chkAutoSynch.IsChecked.Value;
            grpSDsettings.Header = Title + (bb ? "" : " #").ToString();
            return bb;
        }
        public void VisualsChanged(SDsetting refSDs) // after any visual change; future use
        {
            if (chkAutoSynch.IsChecked.Value) ActiveSetting = refSDs;
            CheckDifference(refSDs);  
        }
        public bool SetActSetting(string SettingName)
        {
            ComboBoxItem found = null; string sn = Path.ChangeExtension(SettingName, "").Trim('.');
            foreach (ComboBoxItem cbi in cbSettings.Items)
            {
                if (sn.Equals(cbi.Content.ToString()))
                {
                    found = cbi; break; 
                }
            }
            cbSettings.SelectedItem = found;
            return !(found is null);
        }
        public void btnSetParams_Click(object sender, RoutedEventArgs e) // set visuals from internal setting; left arrow
        {
            if (ActiveSetting is null) return;
            OnActSettingChange(ActiveSetting);           
        }
        private void btnGetParams_Click(object sender, RoutedEventArgs e) // get visuals to internal setting; right arrow
        {
            SDsetting sds = OnGetVisualsParams();
            if (sds is null) return;
            ActiveSetting = sds; CheckDifference(sds);
        }
        private void cbSettings_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string oldItem = e.RemovedItems.Count > 0 ? (e.RemovedItems[0] as ComboBoxItem)?.Content?.ToString() : null; // before the change           
            if (!(oldItem is null))
            {
                if (sdList.ContainsKey(oldItem) && chkAutoSynch.IsChecked.Value) { sdList[oldItem] = new SDsetting(OnGetVisualsParams()); } // old one
            }
            SDsetting sds = null;
            string newItem = e.AddedItems.Count > 0 ? (e.AddedItems[0] as ComboBoxItem)?.Content?.ToString() : null; // new one
            if (!(newItem is null))
            {
                ActiveSettingName = newItem;
                if (sdList.ContainsKey(newItem) && chkAutoSynch.IsChecked.Value) { sds = sdList[newItem]; OnActSettingChange(sds); } // update with new setting
            }
            CheckDifference(OnGetVisualsParams());
        }
        private void chkAutoRefresh_Checked(object sender, RoutedEventArgs e)
        {
            if (chkAutoSynch.IsChecked.Value)
            {
                btnSetParams.Visibility = Visibility.Collapsed; btnGetParams.Visibility = Visibility.Collapsed;
                cbSettings.Width = 150 + 62; btnSetParams_Click(null, null);
            }
            else
            {
                btnSetParams.Visibility = Visibility.Visible; btnGetParams.Visibility = Visibility.Visible;
                cbSettings.Width = 150;
            }
        }
        private void btnAddParams_Click(object sender, RoutedEventArgs e)
        {
            string newStg = new InputBox("Save current parameters in", ActiveSettingName, "").ShowDialog().Trim();
            if (newStg == "") return;
            SDsetting sds = OnGetVisualsParams(); if (sds is null) return;
            sdList[newStg] = new SDsetting(sds);
            if (newStg.Equals(ActiveSettingName)) { opts?.Log("Error: same name: <" + newStg + "> - no action"); return; }
            else opts?.Log("<" + newStg + "> params setting added");
            bool ar = chkAutoSynch.IsChecked.Value; chkAutoSynch.IsChecked = false; // prevent cbSettings_SelectionChanged
            sdList.UpdateCombo(newStg, cbSettings); chkAutoSynch.IsChecked = ar;
        }
        private void btnDelParams_Click(object sender, RoutedEventArgs e)
        {
            if (sdList.ContainsKey(ActiveSettingName) && sdList.Count > 1)
            {
                int j = cbSettings.SelectedIndex - 1;
                sdList.Remove(ActiveSettingName); cbSettings.Items.Remove(cbSettings.SelectedItem);
                opts?.Log("<" + ActiveSettingName + "> params setting removed");
                cbSettings.SelectedIndex = Utils.EnsureRange(j, 0, cbSettings.Items.Count - 1);
            }
            else { opts?.Log("Error: <" + ActiveSettingName + "> unknown setting "); return; }
            if (!chkAutoSynch.IsChecked.Value) btnSetParams_Click(null, null);
        }
    }
}
