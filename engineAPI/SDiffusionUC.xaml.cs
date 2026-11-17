using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.IO;
using System.Net;
using System.Threading;
using System.Diagnostics;
using System.Net.Sockets;
using Newtonsoft.Json;
using Path = System.IO.Path;
using System.IO.Pipes;
using scripthea.viewer;
using scripthea.options;
using UtilsNS;
using scripthea.SD_params;

namespace scripthea.engineAPI
{
    /// <summary>
    /// Interaction logic for diffusionUC.xaml
    /// </summary>
    public partial class SDiffusionUC : UserControl, interfaceAPI
    {
        public SDiffusionUC()
        {
            InitializeComponent(); 
            opts = new Dictionary<string, string>();
        }
        public SDoptionsWindow SDopts; 
        public SD_params_UC sd_params { get; set; }
        public Dictionary<string, object> vSetting { get => sd_params.vPrms; }
        public Dictionary<string, string> opts { get; set; } // interfaceAPI: main (non API specific) options 
        private Process process4batch1111 = null; private Process process4batchComfy = null;
        private Options genOpts;
        public void Init(ref Options _opts, ref SD_params_UC _sd_params) // init and update visuals from opts
        {
            genOpts = _opts; sd_params = _sd_params;
            btnRunServer.ToolTip = genOpts.engine.A1111 ? "Open local SD A1111/Forge server" : "Open local SD ComfyUI server";

            sd_api_uc.btnSDoptions.Click -= btnSDoptions_Click; sd_api_uc.btnSDoptions.Click += btnSDoptions_Click;
            sd_api_uc.ActivateEvent -= OnActivateEvent; sd_api_uc.ActivateEvent += OnActivateEvent;
            //sdScriptUC.btnSDoptions.Click -= btnSDoptions_Click; sdScriptUC.btnSDoptions.Click += btnSDoptions_Click;

            if (SDopts is null) SDopts = new SDoptionsWindow(genOpts.engine.engineType);
            tempRegulator.Init(ref SDopts.sdOpts); SDopts.nVidiaHwAvailable = tempRegulator.nVidiaHWAvailable;
            opts2Visual(genOpts.engine.A1111 || genOpts.engine.Comfy);
        }
        public event ActivateHandler ActivateEvent;
        private void OnActivateEvent(bool oldState, bool newState)
        {
            if (oldState != newState) // only on switching
            { 
                PossibleRunServer();
                ActivateEvent?.Invoke(oldState, newState); 
            }
        }
        private void opts2Visual(bool APIcomm)  // comfyUI mode is visually APIcommSD
        {
            if (APIcomm) 
            {
                //if (changeAPIcom1111) if (sdScriptUC.IsConnected) sdScriptUC.CloseServer();
                sd_api_uc.Visibility = Visibility.Visible; //sdScriptUC.Visibility = Visibility.Collapsed;
                sd_api_uc.Init(ref SDopts, ref genOpts, sd_params); 
            }
            else
            {
                sd_api_uc.Finish();
                //sdScriptUC.Visibility = Visibility.Visible; sd_api_uc.Visibility = Visibility.Collapsed;                    
                //sdScriptUC.Init(ref SDopts); 
            }
            //var ap = OnAPIparams(true); // ???           
            tempRegulator.opts2Visual();
            PossibleRunServer();
        }
        private bool PossibleRunServer()
        {
            if (!sd_api_uc.active && SDopts != null && genOpts != null)
            {
                if (genOpts.engine.A1111)
                {
                    VisualHelper.SetButtonEnabled(btnRunServer, SDopts.IsSDloc1111(SDopts.sdOpts.SDloc1111, false));
                }
                if (genOpts.engine.Comfy)
                {
                    VisualHelper.SetButtonEnabled(btnRunServer, SDopts.IsSDlocComfy(SDopts.sdOpts.SDlocComfy, false)); 
                }
            }
            else btnRunServer.IsEnabled = false; // the server is running
            if (btnRunServer.IsEnabled) { btnRunServer.Foreground = Brushes.DarkRed; btnRunServer.BorderBrush = Brushes.DarkRed; }
            else { btnRunServer.Foreground = Brushes.DarkGray; btnRunServer.BorderBrush = Brushes.DarkGray; }
            return btnRunServer.IsEnabled;
        }
        public void Finish()
        {
            tempRegulator.Finish();
            sd_api_uc.Finish(); //sdScriptUC.Finish();
            if (SDopts is null) return;
            if (SDopts.sdOpts.autoCloseCmd && genOpts.general.AppTerminating) closeProcess();
            SDopts.keepOpen = false; SDopts.Close(); SDopts = null;
        }
        public void Broadcast(string msg)
        {
            //if (SDopts.opts.APIcommSD) return;
            if (msg.Equals("end.scan", StringComparison.OrdinalIgnoreCase) && SDopts.sdOpts.closeAtEndOfScan)
            {
               //sdScriptUC.reStartServers(true); Log("SD comm. has been reset.", Brushes.Tomato);
            }                
        }
        public event Utils.LogHandler OnLog;
        protected void Log(string txt, SolidColorBrush clr = null)
        {
            if (OnLog != null) OnLog(txt, clr);
        }
        
        public event PossibleParamsHandler PossibleParamsEvent;
        protected Dictionary<string, TypeCode> OnPossibleParams()
        {
            return PossibleParamsEvent?.Invoke();
        }

        public string APIaddress { get => sd_api_uc.url; }
        public bool isDocked { get { return true; } }
        public UserControl userControl { get { return this as UserControl; } }
        public bool isEnabled  // connected and working (depends on the API)
        {
            get
            {
                return sd_api_uc.active;
                //else return sdScriptUC.IsConnected;
            }  
        }
        private void SimulatorImage(string filepath) // copy random simulator file to filepath
        {
            File.Copy(SimulFolder.RandomImageFile, filepath);
        }
        public bool GenerateImage(string prompt, string imageDepotFolder, Dictionary<string, object> prms, ref ImageInfo ii) // returns the filename of saved/copied in ImageDepoFolder image 
        {
            if (!isEnabled) { ii = null; return false; } 
            tempRegulator.tempRegulate(); bool rslt = false; 
            string filename = Utils.timeName(); // target image 
            string folder = imageDepotFolder.EndsWith("\\") ? imageDepotFolder : imageDepotFolder + "\\"; opts["IDfolder"] = folder;
            string fullFN = Path.Combine(folder, Path.ChangeExtension(filename, ".png"));
            if (File.Exists(fullFN))
            {
                fullFN = Utils.AvoidOverwrite(fullFN); // new name
                filename = Path.ChangeExtension(Path.GetFileName(fullFN), "");
            }            
            if (genOpts.engine.Comfy) prms["positive"] = cUtils.RemoveSpecialChars(prompt); 
            else prms["prompt"] = cUtils.RemoveSpecialChars(prompt);

            Dictionary<string, object> apOut;

            /*Dictionary<string, TypeCode> possParams = null;
            if (genOpts.engine.A1111) possParams = new Dictionary<string, TypeCode>(sd_api.possibleParams);
            if (genOpts.engine.Comfy) possParams = new Dictionary<string, TypeCode>(SDsideComfy.possParams);
            if (!sd_api_uc.CheckObjDict(ref prms, possParams, true)) { return false; }*/

            rslt = sd_api_uc.GenerateImage(fullFN, prms, out apOut);
                
            ii = new ImageInfo(apOut);
            return rslt;
        }
        private void lb1_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender.Equals(lb1)) Utils.AskTheWeb("Stable+Diffusion+text-to-image+generator");
            if (sender.Equals(lb2)) Utils.CallTheWeb("https://stability.ai/");            
            //if (sender.Equals(btnRunServer)) Utils.CallTheWeb("http://127.0.0.1:7860/");
        }        
        private void btnSDoptions_Click(object sender, RoutedEventArgs e)
        {
            SDopts.opts2Visual(); SDopts.ShowDialog();
            opts2Visual(genOpts.engine.A1111 || genOpts.engine.Comfy); 
        }
        private void closeProcess()
        {
            try
            {
                if (process4batch1111 != null)
                {
                    if (process4batch1111.HasExited)
                    {
                        Console.WriteLine($"Process 1111 exited with code: {process4batch1111.ExitCode}");
                        Console.WriteLine($"Process 1111 exit time: {process4batch1111.ExitTime}");
                        return;
                    }                   
                    if (!process4batch1111.CloseMainWindow())
                    {
                        //If the main window cannot be closed, kill the process
                        process4batch1111.Kill();
                    }
                }
                if (process4batchComfy != null)
                {
                    if (process4batchComfy.HasExited)
                    {
                        Console.WriteLine($"Process Comfy exited with code: {process4batchComfy.ExitCode}");
                        Console.WriteLine($"Process Comfy exit time: {process4batchComfy.ExitTime}");
                        return;
                    }
                    if (!process4batchComfy.CloseMainWindow())
                    {
                        //If the main window cannot be closed, kill the process
                        process4batchComfy.Kill();
                    }
                }
            }
            catch (Exception ex) { Log("Error: SD server -> " + ex.Message); } 
        }
        private void btnRunServer_Click(object sender, RoutedEventArgs e)
        {
            if (genOpts.engine.A1111) 
            { 
                if (!SDopts.IsSDloc1111(SDopts.sdOpts.SDloc1111, true)) return; 
                process4batch1111 = Utils.RunBatchFile(SDopts.sdOpts.SDloc1111);
                if (process4batch1111.HasExited)
                {
                    Console.WriteLine($"Process exited with code: {process4batch1111.ExitCode}");
                    Console.WriteLine($"Process exit time: {process4batch1111.ExitTime}");                
                }
            }
            if (genOpts.engine.Comfy)
            { 
                if (!SDopts.IsSDlocComfy(SDopts.sdOpts.SDlocComfy, true)) return;
                process4batchComfy = Utils.RunBatchFile(SDopts.sdOpts.SDlocComfy);                       
                if (process4batchComfy.HasExited)
                {
                    Console.WriteLine($"Process Comfy exited with code: {process4batchComfy.ExitCode}");
                    Console.WriteLine($"Process Comfy exit time: {process4batchComfy.ExitTime}");
                    return;
                }
            }
        }
    }


}

