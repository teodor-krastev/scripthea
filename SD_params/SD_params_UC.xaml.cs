using System;
using System.Collections.Generic;
using System.IO;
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
using Path = System.IO.Path;
using scripthea.viewer;
using scripthea.options;
using scripthea.visualComps;
using UtilsNS;
using scripthea.engineAPI;
using Newtonsoft.Json.Linq;

namespace scripthea.SD_params
{
    public interface iSDparamsUC
    {
        void Init(ref Options _opts, ref interfaceAPI _iAPI); // coupled with Finish
        void Finish(); // coupled with Init (not a destructor)
        bool isEnabled { get; set; }
        SDsettingsUC sdSettingsUC { get; }
        UserControl userControl { get; }
        void OnActSettingChange(SDsetting sds); // from setting to visuals; left arrow
        SDsetting OnGetVisualsParams(); // not to be used in GenerateImage
        SDsetting vPrms { get; } // get visuals parameters from the change buffer 
        Dictionary<string, TypeCode> possiblePrms { get; }
        dynamic get(string prmName);        
        bool set(string prmName, dynamic prmValue);
        List<Tuple<string, string>> HelpList();
        event DegunJsonHandler DebugJsonEvent;
    }
    public delegate void DegunJsonHandler(string msg, string json, bool append);
    /// <summary>
    /// Interaction logic for SD_API_UC.xaml
    /// </summary>
    public partial class SD_params_UC : UserControl
    {
        //private 
        public SD_params_UC()
        {
            InitializeComponent();
        }
        private bool locked = false; // lock params from visuals
        public Options opts { get; private set; }
        public Dictionary<EngineType, iSDparamsUC> engines;
        public void OnDebugJson(string msg, string json, bool append)
        {
            if (opts != null) if (!opts.general.debug) return;
            string text = msg+'\n'+JToken.Parse(json).ToString(Formatting.Indented);

            if (!append) rtbShowJson.Document.Blocks.Clear();
            rtbShowJson.Document.Blocks.Add(new Paragraph(new Run(text)));
        }
        public void Init(ref Options _opts, interfaceAPI _iAPI) //string _APIaddress
        {
            opts = _opts;
            foreach (TabItem ti in tcSDparams.Items)
                if (opts.general.debug) ti.Visibility = Visibility.Visible;
                else ti.Visibility = Visibility.Collapsed;
            if (engines is null)
            {
                engines = new Dictionary<EngineType, iSDparamsUC>
                {  {EngineType.forge, forge_paramsUC }, { EngineType.comfy, comfy_paramsUC }, { EngineType.addon, addon_paramsUC } };                  
            }            
            if (opts.engine.engineType == EngineType.unknown) { /*opts.Log("Warning: locate image generator!");*/ return; }
            if (IsEnabled)
            {
                engines[opts.engine.engineType].sdSettingsUC.Locked = false;
                engines[opts.engine.engineType].Init(ref _opts, ref _iAPI);  // current engine type
            }                
            engines[opts.engine.engineType].DebugJsonEvent += OnDebugJson;
            tcSDparams.SelectedIndex = (int)opts.engine.engineType;
            engines[opts.engine.engineType].sdSettingsUC.Locked = false;
        }
        public void Finish()
        {
            foreach(var engine in engines)
            {
                if (!(engine.Value.sdSettingsUC.sdList is null))
                    engine.Value.Finish(); 
            }                               
        }
        public Dictionary<string, TypeCode> possiblePrms
        {
            get => engines[opts.engine.engineType].possiblePrms;
        }
        public SDsetting vPrms 
        {
            get 
            {
                if (engines is null) return null; SDsetting sds = null;
                try
                {
                    sds = engines[opts.engine.engineType].OnGetVisualsParams();
                }
                catch (Exception e) 
                {
                    if (opts.general.debug) opts.Log("Error: in reading visuals [365]");
                    sds = engines[opts.engine.engineType].vPrms; 
                }
                return sds;
            }
            set 
            {
                if (engines is null) return;
                engines[opts.engine.engineType].OnActSettingChange(value);
            }
        }
        private void btnClear_Click(object sender, RoutedEventArgs e)
        {
            rtbShowJson.Document.Blocks.Clear();
        }
        //pppppppppppppppppppppppppppppppppppppppppppppppp
        protected dynamic get(string prmName) 
        {
            if (opts.engine.engineType == EngineType.unknown) { opts.Log("Error: unknown image generator!"); return false; }
            if (!engines[opts.engine.engineType].isEnabled) { opts.Log("Error: disabled generator!"); return false; }
            return engines[opts.engine.engineType].get(prmName);
        }
        protected bool set(string prmName, dynamic prmValue) 
        {
            if (opts.engine.engineType == EngineType.unknown) { opts.Log("Error: unknown image generator!"); return false; }
            if (!engines[opts.engine.engineType].isEnabled) { opts.Log("Error: disabled generator!"); return false; }            
            return engines[opts.engine.engineType].set(prmName, prmValue);
        }               
        public List<Tuple<string, string>> HelpList()
        {
            if (opts.engine.engineType == EngineType.unknown) { opts.Log("Error: unknown image generator!"); return null; }
            return engines[opts.engine.engineType].HelpList();
        }
    }
}
