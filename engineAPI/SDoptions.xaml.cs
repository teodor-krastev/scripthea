using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Path = System.IO.Path;
using Microsoft.WindowsAPICodePack.Dialogs;
using scripthea.options;
using UtilsNS;

namespace scripthea.engineAPI
{
    public class SDoptions // configuration only (the main state/switch is in sdOpts)
    {
        public SDoptions()
        {
        }
        // common
        public int TimeOutImgGen;
        public bool autoCloseCmd;
        // A1111/ComfyUI
        public string SDloc1111;
        //public bool APIcommSD; // if APIcommSD then API vs pyScript switch 
        public bool closeAtEndOfScan;
        public bool measureGPUtemp;
        public bool ValidateScript;
        public bool ValidateAPI;

        public string SDlocComfy;
        // GRU temperature
        public bool GPUtemperature;
        public int GPUThreshold;
        public int GPUstackDepth;        

        public void save(string configFilename)
        {
            File.WriteAllText(configFilename, JsonConvert.SerializeObject(this, Formatting.Indented));
        }
    }
    /// <summary>
    /// Interaction logic, load & save for GeneralOptions genOptions
    /// </summary>
    public partial class SDoptionsWindow : Window
    {
        protected string configFilename = Path.Combine(Utils.configPath, "StableDiffusion.cfg");  
        public bool keepOpen = true; public SDoptions sdOpts; EngineType engineType;
        public bool? ValidScript { get; private set; } = null; // unvalidated
        public bool? ValidAPI { get; private set; } = null; // unvalidated
        /// <summary>
        /// dialog box constructor; reads from file or creates new options object
        /// </summary>
        public SDoptionsWindow(EngineType _engineType)
        {
            InitializeComponent(); engineType = _engineType;
            numTimeOutImgGen.Maximum = 1000; numTimeOutImgGen.Minimum = 10;
            numGPUThreshold.Maximum = 100; numGPUThreshold.Minimum = 2;
            numGPUstackDepth.Maximum = 100; numGPUstackDepth.Minimum = 2;
            if (File.Exists(configFilename))
            {
                string fileJson = File.ReadAllText(configFilename);
                sdOpts = JsonConvert.DeserializeObject<SDoptions>(fileJson);
            }
            else { sdOpts = new SDoptions(); sdOpts.ValidateScript = true; sdOpts.ValidateAPI = true; }

            switch (engineType)
            {
                case EngineType.forge: Title += "  (A1111/Forge mode)";
                tabCtrl.SelectedItem = tiForge; //tiForge.IsEnabled = true; 
                    if (sdOpts.ValidateAPI) ValidateAPI1111();
                    break;
                case EngineType.comfy: Title += "  (ComfyUI mode)";
                tabCtrl.SelectedItem = tiComfyUI; //tiForge.IsEnabled = false;
                    break;
                case EngineType.addon: // maybe later                   
                    break;
            }
            //tiComfyUI.IsEnabled = !tiForge.IsEnabled;           
        }
        public event Utils.LogHandler OnLog;
        protected void Log(string txt, SolidColorBrush clr = null)
        {
            if (OnLog != null) OnLog(txt, clr);
            else Utils.TimedMessageBox(txt, "Warning", 3500);
        }
        public bool nVidiaHwAvailable { get; set; }
        
        /// <summary>
        /// the point of the dialog, readable everywhere
        /// </summary>
        
        private void Visual2sdOpts()
        {
            sdOpts.SDloc1111 = tbSDloc1111.Text;
            sdOpts.ValidateAPI = chkValidateAPI.IsChecked.Value;

            sdOpts.SDlocComfy = tbSDlocComfy.Text;

            sdOpts.measureGPUtemp = chkMeasureGPUtemp.IsChecked.Value;
            sdOpts.GPUtemperature = chkGPUtemperature.IsChecked.Value;
            sdOpts.GPUThreshold = numGPUThreshold.Value;
            sdOpts.GPUstackDepth = numGPUstackDepth.Value;
        
            sdOpts.TimeOutImgGen = numTimeOutImgGen.Value;
            sdOpts.autoCloseCmd = chkAutoCloseCmd.IsChecked.Value;
        }
        
        public void opts2Visual()
        {
            if (IsSDloc1111(sdOpts.SDloc1111)) tbSDloc1111.Text = sdOpts.SDloc1111;
            chkValidateAPI.IsChecked = sdOpts.ValidateAPI || !ValidateAPI1111();

            if (IsSDlocComfy(sdOpts.SDlocComfy)) tbSDlocComfy.Text = sdOpts.SDlocComfy;

            numTimeOutImgGen.Value = sdOpts.TimeOutImgGen;
            chkAutoCloseCmd.IsChecked = sdOpts.autoCloseCmd;

            chkMeasureGPUtemp.IsChecked = sdOpts.measureGPUtemp;
            chkGPUtemperature.IsChecked = sdOpts.GPUtemperature;
            numGPUThreshold.Value = sdOpts.GPUThreshold; 
            numGPUstackDepth.Value = sdOpts.GPUstackDepth;
            chkMeasureGPUtemp_Checked(null, null);
        }
        /// <summary>
        /// Accepting and saving the changes
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void OKButton_Click(object sender, RoutedEventArgs e) // visual to internal 
        {
            Visual2sdOpts();
            sdOpts.save(configFilename);
            Hide();
        }
        /// <summary>
        /// Cancel without modifications
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }
        private void wndSDOptions_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = keepOpen; Hide();
        }
        public bool IsSDloc1111(string bat, bool warning = true) 
        {
            bool bb = File.Exists(bat); if (!bb) return false;
            string folder = bb ? Path.GetDirectoryName(bat) : "";
            if (bb) bb &=  Directory.Exists(Path.Combine(folder, "scripts")) && Directory.Exists(Path.Combine(folder, "modules"));
            if (!bb && warning && !folder.Equals("")) Utils.TimedMessageBox("The folder <" + folder + "> does not look like a Stable Diffusion A1111/Forge installation.", "Problem", 5000);
            if (bb) gbSDloc1111.BorderBrush = Brushes.Silver;
            else gbSDloc1111.BorderBrush = Brushes.OrangeRed;
            return bb;
        }
        public bool IsSDlocComfy(string bat, bool warning = true)
        {
            bool bb = File.Exists(bat); if (!bb) return false;
            string folder = bb ? Path.GetDirectoryName(bat) : "";
            if (bb) bb &= Directory.Exists(Path.Combine(folder, "ComfyUI")) && Directory.Exists(Path.Combine(folder, "python_embeded"));
            if (!bb && warning && !folder.Equals("")) Utils.TimedMessageBox("The folder <" + folder + "> does not look like a Stable Diffusion ComfyUI installation.", "Problem", 5000);
            if (bb) gbSDloc1111.BorderBrush = Brushes.Silver;
            else gbSDloc1111.BorderBrush = Brushes.OrangeRed;
            return bb;
        }
        public bool ValidateAPI1111()
        {
            if (engineType != EngineType.forge) return true;
            ValidAPI = false;
            if (!IsSDloc1111(sdOpts.SDloc1111)) return false;
            string batLoc = sdOpts.SDloc1111;
            List<string> ls = Utils.readList(batLoc, false); 
            bool found = false; int j = -1;
            for (int i = 0; i < ls.Count; i++)
            {
                if (!ls[i].StartsWith("set COMMANDLINE_ARGS")) continue;
                string ss = ls[i].Remove(0,20); j = i;
                string[] sa = ss.Split(' ');                
                foreach (string sb in sa)
                {
                    found = sb.Equals("--api",StringComparison.InvariantCultureIgnoreCase);
                    if (found) { ValidAPI = true; return true; }
                }                    
            }
            if (MessageBox.Show("Command line parameter(--api) in webui-user.bat is missing.\r Correct webui-user.bat for API access to Stable Diffusion?\r\r Yes - recommended", "",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.No) return false;
            if (j == -1) return false;
            ls[j] = ls[j] + " --api";
            Utils.writeList(batLoc, ls);
            ValidAPI = true; return true; 
        }
        // C:\Software\stable-diffusion-webui-forge\webui-user.bat - OK
        private void btnBrowse_Click(object sender, RoutedEventArgs e)
        {
            CommonOpenFileDialog dialog = new CommonOpenFileDialog();
            dialog.InitialDirectory = File.Exists(tbSDloc1111.Text) ? Path.GetDirectoryName(tbSDloc1111.Text) : Utils.basePath;
            dialog.DefaultExtension = ".bat"; dialog.Filters.Add(new CommonFileDialogFilter("batch file", "bat"));
            if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
            {
                if (IsSDloc1111(dialog.FileName)) 
                {
                    tbSDloc1111.Text = dialog.FileName; sdOpts.SDloc1111 = dialog.FileName; // ValidatePyScript();
                }
            }
            Activate();
            Topmost = true;  // important
            Topmost = false; // important
            Focus();         // important
        }
        private void btnBrowseComfy_Click(object sender, RoutedEventArgs e)
        {
            CommonOpenFileDialog dialog = new CommonOpenFileDialog();
            dialog.InitialDirectory = File.Exists(tbSDlocComfy.Text) ? Path.GetDirectoryName(tbSDlocComfy.Text) : Utils.basePath;
            dialog.DefaultExtension = ".bat"; dialog.Filters.Add(new CommonFileDialogFilter("batch file", "bat"));
            if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
            {
                if (IsSDlocComfy(dialog.FileName))
                {
                    tbSDlocComfy.Text = dialog.FileName; sdOpts.SDloc1111 = dialog.FileName; 
                }
            }
            Activate();
            Topmost = true;  // important
            Topmost = false; // important
            Focus();         // important
        }
        private void chkMeasureGPUtemp_Checked(object sender, RoutedEventArgs e)
        {
            if (nVidiaHwAvailable && chkMeasureGPUtemp.IsChecked.Value) // same controls different labels
            {
                groupGPUtmpr.Header = "      nVidia GPU temperature feedack"; lbGPUvalue.Content = "Threshold [°C]";
                lbGPUvalueDepth.Visibility = Visibility.Visible; numGPUstackDepth.Visibility = Visibility.Visible;
            }
            else
            {
                groupGPUtmpr.Header = "      non-nVidia GPU temperature control"; lbGPUvalue.Content = "Delay ";
                lbGPUvalueDepth.Visibility = Visibility.Collapsed; numGPUstackDepth.Visibility = Visibility.Collapsed;
            }
        }
        private void wndSDOptions_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key.Equals(Key.F1))
            {
                Utils.CallTheWeb("https://scripthea.com?pg=sd-api");
            }           
        }
    }
}
