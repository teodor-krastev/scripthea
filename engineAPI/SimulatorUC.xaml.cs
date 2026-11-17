using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.WindowsAPICodePack.Dialogs;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Path = System.IO.Path;
using scripthea.master;
using scripthea.viewer;
using scripthea.options;
using UtilsNS;
using scripthea.SD_params;

namespace scripthea.engineAPI
{
    public static class SimulFolder
    {
        public static string imageSimulFolder
        {
            get { return Path.Combine(SctUtils.defaultImageDepot,"Simulator"); }
        }           
        public static string RandomImageFile
        {
            get 
            { 
                List<string> orgFiles = new List<string>(Directory.GetFiles(imageSimulFolder, "*.png"));
                if (orgFiles.Count.Equals(0)) throw new Exception("Wrong simulator image folder ->" + imageSimulFolder);
                Random rnd = new Random(Convert.ToInt32(DateTime.Now.TimeOfDay.TotalSeconds));
                return orgFiles[rnd.Next(orgFiles.Count - 1)];                 
            }
        }
    }
    /// <summary>
    /// Interaction logic for SimulatorUC.xaml
    /// </summary>
    public partial class SimulatorUC : UserControl, interfaceAPI
    {
        public SimulatorUC()
        {
            InitializeComponent();
            opts = new Dictionary<string, string>();                    
        }
        private Options optsRef;
        public Dictionary<string, string> opts { get; set; }
        public SD_params_UC sd_params { get; set; }
        public Dictionary<string, object> vSetting { get => sd_params.vPrms; }

        public void Init(ref Options _opts, ref SD_params_UC _sd_params) { optsRef = _opts; sd_params = _sd_params; }
        public void Finish() { }
        public void Broadcast(string msg)
        {
        }
        public event Utils.LogHandler OnLog;
        protected void Log(string txt, SolidColorBrush clr = null)
        {
            if (OnLog != null) OnLog(txt, clr);
        }
        public event PossibleParamsHandler PossibleParamsEvent;        
        public event ActivateHandler ActivateEvent;
        public string APIaddress { get => ""; }
        public bool isDocked { get { return false; } }
        public UserControl userControl { get { return this as UserControl; } }
        public bool isEnabled { get { return true; } }
        public bool GenerateImage(string prompt, string imageDepotFolder, Dictionary<string, object> apIn, ref ImageInfo ii)
        {
            if (Directory.Exists(imageDepotFolder)) opts["IDfolder"] = imageDepotFolder;
            else opts["IDfolder"] = SctUtils.defaultImageDepot;

            Utils.Sleep(10000);

            string filename = Path.ChangeExtension(Utils.timeName(), ".png");
            File.Copy(SimulFolder.RandomImageFile, Path.Combine(opts["IDfolder"], filename));
            ii = new ImageInfo() { filename = filename, imageGenerator = ImageInfo.ImageGenerator.StableDiffusion }; 
            return true;
        }        
        private void btnGenerate_Click(object sender, RoutedEventArgs e)
        {
            imgSimul.Source = ImgUtils.UnhookedImageLoad(SimulFolder.RandomImageFile);
        }
    }
}
