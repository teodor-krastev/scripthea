using System;
using System.Collections.Generic;
using System.IO;
using System.ComponentModel;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;
using scripthea.viewer;
using scripthea.master;
using scripthea.options;
using UtilsNS;
using scripthea.SD_params;

namespace scripthea.engineAPI
{
    public delegate void APIchangeHandler(bool? showIt);
    public delegate Dictionary<string, TypeCode> PossibleParamsHandler();
    public delegate void ActivateHandler(bool oldState, bool newState);
    /// <summary>
    /// Common interface to all APIs
    /// </summary>
    public interface interfaceAPI // common interface for Forge, Comfy and Addon
    {
        Dictionary<string, string> opts { get; set; } // visual adjustable options to that particular API, keep it in synchro with the visuals 
        void Init(ref Options _opts, ref SD_params_UC _sd_params); // coupled with Finish, not a constructor
        void Finish(); // coupled with Init (not a destructor)
        void Broadcast(string msg);
        event Utils.LogHandler OnLog; // @ is for internal comm
        //event APIchangeHandler APIchangeEvent; // optim later
        /*event PossibleParamsHandler PossibleParamsEvent;*/
        event ActivateHandler ActivateEvent;
        SD_params_UC sd_params { get; }
        string APIaddress { get; } // if applicable
        bool isDocked { get; }
        UserControl userControl { get; }
        bool isEnabled { get; } // connected and working (depends on the API)
        bool GenerateImage(string prompt, string imageDepotFolder, Dictionary<string, object> prms, ref ImageInfo ii); // returns ImageInfo of saved in imageDepoFolder image 
    }
    /// <summary>
    /// Interaction logic for controlAPI.xaml
    /// </summary>
    public partial class ControlAPI : Window
    {
        public Dictionary<string, interfaceAPI> interfaceAPIs;
        protected Options opts; SD_params_UC sd_params;
        public ControlAPI(ref Options _opts, ref SD_params_UC _sd_params)
        {
            InitializeComponent(); opts = _opts; sd_params = _sd_params;
            interfaceAPIs = new Dictionary<string, interfaceAPI>();
            visualControl("SDiffusion", new SDiffusionUC()).OnLog += new Utils.LogHandler(opts.Log); 
            visualControl("AddonGen", new AddonGenUC()).OnLog += new Utils.LogHandler(opts.Log);
            //visualControl("Simulation", new SimulatorUC()).OnLog += new Utils.LogHandler(opts.Log);
            switch (opts.engine.engineType)
            {
                case EngineType.forge:
                case EngineType.comfy: _activeAPIname = "SDiffusion";
                    break;
                case EngineType.addon: _activeAPIname = "AddonGen";
                    break;
                default: _activeAPIname = "AddonGen"; // fall back
                    break;
            }            
            tabControl.SelectedIndex = 0;

            backgroundWorker1 = new BackgroundWorker();
            backgroundWorker1.DoWork += backgroundWorker1_DoWork;
            backgroundWorker1.RunWorkerCompleted += backgroundWorker1_RunWorkerCompleted;
            backgroundWorker1.WorkerReportsProgress = true;
        }      
        protected BackgroundWorker backgroundWorker1;
        public bool IsBusy { get { return backgroundWorker1.IsBusy; } }

        public delegate void APIEventHandler(string imageFilePath, bool success);
        public event APIEventHandler OnQueryComplete;
        protected void QueryComplete(string imageFilePath, bool success)
        {
            if ((OnQueryComplete != null)) OnQueryComplete(imageFilePath, success);
        }
        private interfaceAPI visualControl(string APIname, UserControl uc) // add iAPI
        {
            uc.Name = APIname.ToLower() + "UC"; interfaceAPIs.Add(APIname, (interfaceAPI)uc); 
            if (!interfaceAPIs[APIname].isDocked)
            {
                TabItem ti = new TabItem(); ti.Header = APIname;
                uc.Height = Double.NaN; uc.Width = Double.NaN; uc.Margin = new Thickness(0, 0, 0, 0);
                ti.Content = uc; ti.Visibility = Visibility.Collapsed; tabControl.Items.Add(ti);
            }
            return interfaceAPIs[APIname];
        }
        private string _activeAPIname;
        public string activeAPIname
        {
            get { return _activeAPIname; }
            set
            {
                if (!interfaceAPIs.ContainsKey(value)) { Utils.TimedMessageBox("No API: " + value); return; }      
                if (interfaceAPIs.ContainsKey(activeAPIname)) interfaceAPIs[_activeAPIname]?.Finish(); 
                _activeAPIname = value;
                if (interfaceAPIs.ContainsKey(activeAPIname)) interfaceAPIs[_activeAPIname]?.Init(ref opts, ref sd_params);
            }
        }
        public interfaceAPI activeAPI { get { return interfaceAPIs[activeAPIname]; } }

        private string prompt2api, imageFolder; private Dictionary<string, object> params2api; private bool success = false;
        public ImageInfo iInfo; public List<Tuple<string,string>> iiList;    

        private void backgroundWorker1_DoWork(object sender, System.ComponentModel.DoWorkEventArgs e)
        {
            iInfo = new ImageInfo();
            success = activeAPI.GenerateImage(prompt2api, imageFolder, params2api, ref iInfo); // calling API
        }
        private void backgroundWorker1_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            switch (activeAPIname)
            {
                /*case "Simulation":
                    QueryComplete(Path.Combine(imageFolder, iInfo.filename), true);
                    break;*/
                 case "AddonGen":
                    //QueryComplete(Path.Combine(imageFolder, iInfo.filename), success);
                    //break;
                case "SDiffusion": // take imageFolder, imageName (filename) and success
                    if (!Directory.Exists(imageFolder)) { opts.Log("Error[348]: folder <"+ imageFolder + "> is not found"); QueryComplete("", false); return; }
                    if (iInfo is null) { opts.Log("Error[349]: no object/filename"); QueryComplete("", false); return; }
                    if (iInfo.filename is null) { opts.Log("Error[350]: no filename"); QueryComplete("", false); return; }
                    if (success)
                    {
                        if (File.Exists(Path.Combine(imageFolder, iInfo.filename)))
                        {
                            string desc = Path.Combine(imageFolder, SctUtils.descriptionFile);
                            if (!File.Exists(desc)) // create an empty iDepot 
                            {
                                ImageInfo.ImageGenerator ig = activeAPIname.Equals("SDiffusion") ? ImageInfo.ImageGenerator.StableDiffusion : ImageInfo.ImageGenerator.AddonGen;
                                ImageDepot.SD_WebUI sdw = ImageDepot.SD_WebUI.NA; // default
                                if (ig.Equals(ImageInfo.ImageGenerator.StableDiffusion))
                                {
                                    sdw = (opts.engine.A1111) ? ImageDepot.SD_WebUI.A1111 : ImageDepot.SD_WebUI.ComfyUI;
                                }
                                ImageDepot df = new ImageDepot(imageFolder, ig, sdw, true);
                                df.Save(true); df = null;
                            }
                            using (StreamWriter sw = File.AppendText(desc))
                            {
                                bool bb = iInfo != null;
                                if (bb) bb &= iInfo.IsEnabled(); 
                                if (bb) sw.WriteLine(iInfo.To_String());
                                else opts.Log("Error[342]: wrong image file");                                
                            }
                            QueryComplete(Path.Combine(imageFolder, iInfo.filename), true); // hooray ;)
                            iiList?.Add(new Tuple<string, string>(iInfo.prompt,iInfo.filename));                            
                        }
                        else { opts.Log("Error[195]: image file lost"); return; } 
                    }
                    else  // sadly :(   
                    {
                        if (iInfo is null) { QueryComplete("", false); return; }
                        if (iInfo.filename is null) { QueryComplete("", false); return; }
                        QueryComplete(Path.Combine(imageFolder, iInfo.filename), false);
                    }
                    break;
            }            
        }
        public void Query(string prompt, string _imageDepoFolder, Dictionary<string, object> _params2api) // fire event at the end
        {
            if (IsBusy) { opts.Log("...I'm busy"); return; }
            if (Directory.Exists(_imageDepoFolder)) imageFolder = _imageDepoFolder.EndsWith("\\") ? _imageDepoFolder : _imageDepoFolder + "\\";
            else Utils.TimedMessageBox("No directory: " + _imageDepoFolder);
            prompt2api = prompt; params2api = _params2api;
            backgroundWorker1.RunWorkerAsync();
         }
        public void about2Show(ref Options _opts)
        {
            Dictionary<string, string> tempOpts = new Dictionary<string, string>(activeAPI.opts);
            activeAPI.Init(ref _opts, ref sd_params); 
            foreach (TabItem ti in tabControl.Items)
            {               
                if (ti.Header.Equals(activeAPIname))
                {
                    tabControl.SelectedItem = ti;
                    Title = "Text-to-image generator: " + activeAPIname;
                    break;
                }
            }
        }
        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }
        private void btnOK_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }
        public bool eCancel = true;
        private void controlAPIwin_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            opts.general.AppTerminating = true;
            foreach(var api in interfaceAPIs)
            {
                api.Value?.Finish();
            }           
            e.Cancel = eCancel; Hide();
        }
    }

}
