using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Path = System.IO.Path;
using scripthea.python;
using scripthea.viewer;
using scripthea.composer;
using scripthea.engineAPI;
using scripthea.master;
using scripthea.options;
using UtilsNS;
using System.Windows.Controls;

namespace scripthea
{
    /// <summary>
    /// Scripthea is a prompt composer as utility for text-to-image AI generators
    /// </summary>
    public partial class MainWindow : Window
    {
        public AboutWin aboutWin;
        public MainWindow()
        {
            aboutWin = new AboutWin();
            aboutWin.Show();
            InitializeComponent();
        }
        string optionsFile;
        public Options opts;
        public PreferencesWindow preferencesWindow;
        public Dictionary<string, string> clSwitches;
        private BitmapImage penpic;

        private void MainWindow1_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {            
                optionsFile = Path.Combine(Utils.configPath, "Scripthea.cfg"); 
                if (!Directory.Exists(Utils.configPath))
                {
                    string msg = "Fatal error: Directory <" + Utils.configPath + "> does not exist.";
                    Title = msg; Utils.Sleep(3000);
                    throw new Exception(msg);
                }
                if (File.Exists(optionsFile))
                {
                    string json = System.IO.File.ReadAllText(optionsFile);
                    opts = JsonConvert.DeserializeObject<Options>(json);
                    opts.OnLog += new Utils.LogHandler(Log);
                    if (opts.composer.StartupImageDepotFolder != "") opts.composer.ImageDepotFolder = opts.composer.StartupImageDepotFolder;
                    if (opts.composer.ImageDepotFolder is null) opts.composer.ImageDepotFolder = "";
                    if (opts.composer.ImageDepotFolder.Equals("<default.image.depot>")) opts.composer.ImageDepotFolder = SctUtils.defaultImageDepot;
                }
                else opts = new Options();
                opts.engine.InitStage = Options.InitStageSet.loading;
                //if (opts.general.installStage == InstallStages.first) opts.engine.API = "Simulation";
                opts.composer.QueryStatus = Status.Idle;
                aboutWin.Init(ref opts);
                if (opts.general.UpdateCheck) Check4Update(null, null);
                else
                {
                    if (opts.general.NewVersion is null) opts.general.NewVersion = "";
                    if (!opts.general.NewVersion.Equals(""))
                    {
                        aboutWin.lbMessage.Foreground = System.Windows.Media.Brushes.Green; aboutWin.lbMessage.Content = "New release (" + opts.general.NewVersion + ") is available at Scripthea.com !";
                    }
                }
                preferencesWindow = new PreferencesWindow(); preferencesWindow.Init(ref opts); preferencesWindow.btnCheck4Update.Click += new RoutedEventHandler(Check4Update);

                ImageDepotConvertor.ClearEntriesImageDepot = opts.iDutilities.MasterClearEntries;
                // command-line agruments
                clSwitches = new Dictionary<string, string>(); //opts.sMacro.pythonEnabled = false;
                List<string> clArgs = new List<string>(Environment.GetCommandLineArgs());
                foreach (string arg in clArgs)
                {
                    string arg1 = arg.StartsWith("--") ? arg.Substring(2) : arg;
                    string[] args = arg1.Split('=');
                    if (args.Length == 1) { clSwitches.Add(args[0], ""); continue; }
                    if (args.Length == 2) { clSwitches.Add(args[0], args[1]); continue; }
                    Log("Error[225]: command line argument syntax problem");
                }
                Title = "Scripthea - options loaded";

                SettingMainComponents(); 
                FocusControl();
                string penpicFile = Path.Combine(Utils.configPath, "penpic1.png");
                if (File.Exists(penpicFile)) { penpic = ImgUtils.LoadBitmapImageFromFile(penpicFile); imgAbout.Source = penpic.Clone(); }
                else throw new Exception(penpicFile + " file is missing");
                ExplorerPart = opts.general.debug ? 100 : 0;
                gridSplitLeft_MouseDoubleClick(null, null);
                if (opts.general.debug && false) preferencesWindow.ShowWindow(-1, dirTreeUC.history);
            
                tabControl.SelectedItem = tiComposer; //tabControl_SelectionChanged(tabControl, null);
                
                Title = "  Scripthea - text-to-image prompt composer v" + Utils.getAppFileVersion;
                if (opts.general.installStage == InstallStages.first)
                {
                    Log("Assuming that you run Scripthea for the first time:", Brushes.Blue);
                    Log("1. Check and modify (if needed) the default preferences (a gear button above).", Brushes.Blue);
                    Log("2. If you have Stable Diffusion (ComfyUI, A1111 or Forge) installed, switch to your choisen image gen. from Options tab (next to Single and Scan).", Brushes.Blue); 
                    Log("3. Go to SD panel (top/right), open SD Options (teal gear) and set your Stable Diffusion installation locaton", Brushes.Blue);
//                    Log("At the moment Scripthea is set in Simulation mode (not real image generation).", Brushes.Green);
                    Log("Press F1 for Scripthea online help.", Brushes.Green);
                    Log(""); Log("Enjoy Scripthea, now with access to LLM for fashioning your promts, and more than 1.5 milion selected and unique prompts !", Brushes.Maroon);               
                }
                if (opts.general.installStage == InstallStages.second)
                {
                    Log("Assuming that you have reinstalled Scripthea over a previous installation:", Brushes.Blue);
                    Log("1. Check and modify (if needed) the your preferences (a gear button above).", Brushes.Blue);
                    Log("2. Check and modify (if needed) Stable Diffusion (ComfyUI, A1111 or Forge) installation configuration by going to SD Options dialog.", Brushes.Blue);
                    Log("Press F1 for Scripthea online help.", Brushes.Green);
                    Log(""); Log("Enjoy Scripthea, now with access to LLM for fashioning your promts, and more than 1.5 milion selected and unique prompts !", Brushes.Maroon);
                }
            }
            finally { opts.engine.InitStage = Options.InitStageSet.idle; }
        }
        private void SettingMainComponents()
        {
            dirTreeUC.Init(ref opts);
            dirTreeUC.OnActive += new DirTreeUC.SelectHandler(Active);

            queryUC.tbImageDepot.KeyDown += new KeyEventHandler(MainWindow1_KeyDown);
            viewerUC.tbImageDepot.KeyDown += new KeyEventHandler(MainWindow1_KeyDown);
            importUtilUC.tbImageDepot.KeyDown += new KeyEventHandler(MainWindow1_KeyDown);

            Title = "  Scripthea - loading text files...";
            viewerUC.Init(ref opts);
            if (opts.general.debug) { styleCreatorUC.Init(ref opts); tabControl.SelectedItem = tiStyleCreator; }
            else tiStyleCreator.Visibility = Visibility.Collapsed;
            depotMaster.Init(ref opts);
            importUtilUC.Init(ref opts);
            exportUtilUC.Init(ref opts);

            Log("> Welcome to Scripthea" + "  " + (opts.general.debug ? "(in debug mode)" : "")); //Log("");
            Utils.DelayExec(2500, new Action(() => { aboutWin.Hide(); }));
            queryUC.Init(ref opts);
            Left = Utils.EnsureRange(opts.layout.Left, 0, 4000); Top = Utils.EnsureRange(opts.layout.Top, 0, 2000);
            Width = Utils.EnsureRange(Math.Abs(opts.layout.Width), 100, 10000); Height = Utils.EnsureRange(opts.layout.Height, 100, 5000);
            if (opts.layout.Maximized) WindowState = WindowState.Maximized;
            pnlLog.Width = new GridLength(opts.layout.LogColWidth);
            rowLogImage.Height = new GridLength(1);
            colMasterWidth.Width = new GridLength(opts.iDutilities.MasterWidth);
            colImportWidth.Width = new GridLength(opts.iDutilities.ImportWidth);
            colExportWidth.Width = new GridLength(opts.iDutilities.ExportWidth);
            if (opts.composer.SingleAuto != Options.SingleAutoSet.none) queryUC.Compose(null, false);

            // pyCode Init           
            pyCode.Init(ref opts);
            // modules registration in pyCode
            pyCode.Register("qry", queryUC, queryUC.HelpList());
            pyCode.Register("prm", queryUC.sd_params_UC, queryUC.sd_params_UC.HelpList());
            // on/off
            //if (!opts.common.pythonOn) opts.sMacro.pythonEnabled = false; ???
            //if (opts.sMacro.pythonEnabled) tiSMacro.Visibility = Visibility.Visible;            
            //else tiSMacro.Visibility = Visibility.Collapsed;
            pythonSwitch();
        }
        public void pythonSwitch()
        {
            tiSMacro.IsEnabled = opts.sMacro.pythonEnabled;
            if (opts.sMacro.pythonEnabled) tiSMacro.Foreground = Brushes.Black;
            else tiSMacro.Foreground = Brushes.DarkGray;
            if (!opts.sMacro.pythonEnabled && tabControl.SelectedItem == tiSMacro) tabControl.SelectedItem = tiComposer;
        }
        public FocusControl focusControl;
        private void FocusControl()
        {
            focusControl = new FocusControl();
            focusControl.Register("import", importUtilUC);
            focusControl.Register("export", exportUtilUC.iPicker);
            focusControl.Register("query", queryUC);
            if (tiStyleCreator.Visibility == Visibility.Visible) focusControl.Register("style", styleCreatorUC.iPicker);
            focusControl.Register("viewer", viewerUC);
            focusControl.Register("idmA", depotMaster.iPickerA);
            focusControl.Register("idmB", depotMaster.iPickerB);
            //focusControl.Register("idfX", queryUC.cuePoolUC.iPickerX);
            if (opts.general.debug) focusControl.GotTheFocus(styleCreatorUC.iPicker, null);
        }
        public void Check4Update(object sender, RoutedEventArgs e)
        {
            int k = sender is null ? opts.general.LastUpdateCheck : -1;
            aboutWin.Check4Updates(k);
            if (k == -1)
            {
                if (opts.general.NewVersion.Equals("")) preferencesWindow.lbNewVer.Content = "Your version is up to date";
                else preferencesWindow.lbNewVer.Content = "New release: " + opts.general.NewVersion;
            }
        }
        public int ExplorerPart // from 0 to 100% directory tree
        {
            get { return (int)(100 * rowExplorer.Height.Value / (rowLog.Height.Value + rowExplorer.Height.Value)); }
            set
            {
                int vl = Utils.EnsureRange(value, 0, 100);

                rowLog.Height = new GridLength(100 - vl, GridUnitType.Star);
                rowExplorer.Height = new GridLength(vl, GridUnitType.Star);
                if (vl != 100 && vl != 0 && !Utils.isNull(opts))
                {
                    if (vl > 70) //partly shown
                    {
                        gridSplitLog.Visibility = Visibility.Collapsed; rowLogImage.Height = new GridLength(1);
                    }
                    else
                    {
                        gridSplitLeft.Visibility = Visibility.Visible;
                    }
                }
                ExplorerPartChanging();
            }
        }
        private void ExplorerPartChanging()
        {
            chkLog.Visibility = Visibility.Visible; btnClear.Visibility = Visibility.Visible; btnRefresh.Visibility = Visibility.Visible;
            if (ExplorerPart.Equals(0)) { btnRefresh.Visibility = Visibility.Collapsed; }
            if (ExplorerPart.Equals(100)) { chkLog.Visibility = Visibility.Collapsed; btnClear.Visibility = Visibility.Collapsed; }
        }
        private void gridSplitLog2_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            ExplorerPartChanging();
        }
        private void MainWindow1_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            opts.engine.InitStage = Options.InitStageSet.closing;
            opts.layout.Left = Convert.ToInt32(Left);
            opts.layout.Top = Convert.ToInt32(Top);
            opts.layout.Width = Convert.ToInt32(Width);
            opts.layout.Height = Convert.ToInt32(Height);
            opts.layout.Maximized = WindowState == WindowState.Maximized;
            opts.layout.LogColWidth = Convert.ToInt32(pnlLog.Width.Value);
            opts.iDutilities.MasterWidth = Convert.ToInt32(colMasterWidth.Width.Value);
            opts.iDutilities.ImportWidth = Convert.ToInt32(colImportWidth.Width.Value);
            opts.iDutilities.ExportWidth = Convert.ToInt32(colExportWidth.Width.Value);
            opts.sMacro.CodeWidth = Convert.ToInt32(pyCode.colCodeWidth);
            opts.sMacro.LogWidth = Convert.ToInt32(pyCode.colLogWidth);
            opts.sMacro.HelpWidth = Convert.ToInt32(pyCode.colHelpWidth);

            pyCode.Finish();
            importUtilUC.Finish();
            exportUtilUC.Finish();
            if (tiStyleCreator.Visibility == Visibility.Visible) styleCreatorUC.Finish();
            queryUC.Finish();
            viewerUC.Finish();
            dirTreeUC.Finish();
            if (!Utils.isNull(aboutWin)) { aboutWin.closing = true; aboutWin.Close(); }

            string json = JsonConvert.SerializeObject(opts, Formatting.Indented);
            System.IO.File.WriteAllText(optionsFile, json);
            if (!Utils.isNull(preferencesWindow))
            {
                preferencesWindow.keepOpen = false; preferencesWindow.Close();
            }
        }
        private DispatcherTimer dTimer;
        private bool logFlag = true;
        private void chkLog_Checked(object sender, RoutedEventArgs e)
        {
            logFlag = chkLog.IsChecked.Value;
        }
        private void btnClear_Click(object sender, RoutedEventArgs e)
        {
            tbLogger.Document.Blocks.Clear(); imgLast.Source = null;
        }
        public void Log(string msg, SolidColorBrush clr = null)
        {
            try
            {
                string txt = msg.Trim(); bool skipLog = false; // skip log of inner calls
                if (txt.Length > 7)
                    switch (txt.Substring(0, 8)) // if starts with @ - command or mode switch; not real log.
                    {
                        case "@StartGe": // StartGeneration
                            if (Utils.isNull(dTimer))
                            {
                                dTimer = new DispatcherTimer();
                                dTimer.Tick += new EventHandler(dTimer_Tick);
                                dTimer.Interval = new TimeSpan(200 * 10000);
                            }
                            dti = 0; dTimer.Start(); txt = msg.Substring(1);
                            break;
                        case "@EndGene": // EndGeneration
                            Log("@StopRun");
                            string fn = msg.Equals("@EndGeneration") ? "" : txt.Substring(15).Trim();
                            if (rowLogImage.Height.Value < 2) rowLogImage.Height = new GridLength(pnlLog.ActualWidth);
                            if (File.Exists(fn)) { imgLast.Source = ImgUtils.UnhookedImageLoad(fn); gridSplitLeft2_DragCompleted(null, null); } // success
                            else { imgLast.Source = SctUtils.file_not_found; Log("Error[486]: file not found " + fn); }
                            txt = msg.Substring(1);
                            break;
                        case "@StopRun":
                            if (Utils.isNull(dTimer)) { Utils.TimedMessageBox("Error[777]: broken timer", "Warning", 3500); return; }
                            dTimer.Stop(); lbProcessing.Content = "";
                            imgAbout.Source = penpic.Clone();
                            break;
                        case "@CancelR": // CancelRequest 
                            queryUC.Request2Cancel();
                            break;
                        case "@WorkDir":
                            if (Directory.Exists(opts.composer.ImageDepotFolder))
                            {
                                dirTreeUC.refreshTree();
                                dirTreeUC.CatchAFolder(opts.composer.ImageDepotFolder);
                                tbImageDepot.Text = "working image depot -> " + opts.composer.ImageDepotFolder;
                            }
                            else tbImageDepot.Text = "working image depot -> <NOT THERE>";
                            break;
                        case "@Explore":
                            string[] sa = txt.Split('='); if (sa.Length != 2) Utils.TimedMessageBox("Error(#458)");
                            ExplorerPart = Convert.ToInt32(sa[1]); skipLog = true;
                            break;
                        case "query ->":
                            if ((tabControl.SelectedIndex > 0) && (ExplorerPart > 95)) ExplorerPart = 50;
                            break;
                        case "@_Header":
                            string[] sb = txt.Split('='); if (sb.Length != 2) Utils.TimedMessageBox("Error(#459)");
                            Title = "Scripthea - " + sb[1]; skipLog = true;
                            break;
                    }
                if (logFlag && !skipLog)
                {
                    if (txt.StartsWith("@") && !opts.general.debug) return; // skips showing internal messages if not debug    
                    if (ExplorerPart.Equals(100))
                    {
                        if (!txt.StartsWith("@") && !txt.StartsWith("StartGe") && !txt.Equals("---"))
                            Utils.TimedMessageBox(txt, "Warning", 3500);
                    }
                    else Utils.log(tbLogger, txt, clr);
                }
            }
            finally
            {

            }
        }
        /*public void Services(string oper, object prm)
        { 
            switch (oper)
            {
                case "StartGe": // StartGeneration
                    if (Utils.isNull(dTimer))
                    {
                        dTimer = new DispatcherTimer();
                        dTimer.Tick += new EventHandler(dTimer_Tick);
                        dTimer.Interval = new TimeSpan(200 * 10000);
                    }
                    dti = 0; dTimer.Start(); 
                    break;
                case "EndGene": // EndGeneration
                    Log("@StopRun");
                    string fn = msg.Equals("@EndGeneration") ? "" : txt.Substring(15).Trim();
                    if (rowLogImage.Height.Value < 2) rowLogImage.Height = new GridLength(pnlLog.ActualWidth);
                    if (File.Exists(fn)) imgLast.Source = ImgUtils.UnhookedImageLoad(fn); // success
                    else { imgLast.Source = SctUtils.file_not_found; Log("Error[486]: file not found " + fn); }
                    txt = msg.Substring(1);
                    break;
                case "@StopRun":
                    if (Utils.isNull(dTimer)) { Utils.TimedMessageBox("Error[777]: broken timer", "Warning", 3500); return; }
                    dTimer.Stop(); lbProcessing.Content = "";
                    imgAbout.Source = penpic.Clone();
                    break;
                case "@CancelR": // CancelRequest 
                    queryUC.Request2Cancel();
                    break;
                case "@WorkDir":
                    if (Directory.Exists(opts.composer.ImageDepotFolder))
                    {
                        dirTreeUC.refreshTree();
                        dirTreeUC.CatchAFolder(opts.composer.ImageDepotFolder);
                        tbImageDepot.Text = "working image depot -> " + opts.composer.ImageDepotFolder;
                    }
                    else tbImageDepot.Text = "working image depot -> <NOT THERE>";
                    break;
                case "@Explore":
                    string[] sa = txt.Split('='); if (sa.Length != 2) Utils.TimedMessageBox("Error(#458)");
                    ExplorerPart = Convert.ToInt32(sa[1]); skipLog = true;
                    break;
                case "query ->":
                    if ((tabControl.SelectedIndex > 0) && (ExplorerPart > 95)) ExplorerPart = 50;
                    break;
                case "@_Header":
                    string[] sb = txt.Split('='); if (sb.Length != 2) Utils.TimedMessageBox("Error(#459)");
                    Title = "Scripthea - " + sb[1]; skipLog = true;
                    break;
            }
        }*/
        int dti;
        private void dTimer_Tick(object sender, EventArgs e)
        {
            string ch = "";
            switch (dti % 6)
            {
                /*case 0: ch = "--";
                    break;
                case 1: ch = " \\";
                    break;
                case 2: ch = " |";
                    break;
                case 3: ch = " /";
                    break;*/
                case 0: ch = ". ....";
                    break;
                case 1: ch = ".. ...";
                    break;
                case 2: ch = "... ..";
                    break;
                case 3: ch = ".... .";
                    break;
                case 4: ch = "... ..";
                    break;
                case 5: ch = ".. ...";
                    break;
            }
            dti++;
            lbProcessing.Content = ch;

            imgAbout.Source = ImgUtils.ChangeColor(penpic, ImgUtils.ColorFromHue((dti % 20) * 18));
        }
        
        private void tabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string nextDepotFolder(string firstGuess)
            {
                if (SctUtils.checkImageDepot(firstGuess) > -1) return firstGuess;
                if (SctUtils.checkImageDepot(opts.composer.ImageDepotFolder) > -1 && firstGuess.Equals("")) return opts.composer.ImageDepotFolder;
                return viewerUC.emptyText; // SctUtils.defaultImageDepot;
            }
            TabItem oldTab = e.RemovedItems.Count > 0 ? e.RemovedItems[0] as TabItem : null; // before the change           
            TabItem newTab = e.AddedItems.Count > 0 ? e.AddedItems[0] as TabItem : null; // new one
            if (newTab is null || sender != tabControl) return;

            if (newTab.Equals(tiComposer))
            {
                if (queryUC.tcQuery.SelectedItem.Equals(queryUC.tiOptions))
                {
                    ExplorerPart = 100; dirTreeUC.CatchAFolder(queryUC.tbImageDepot.Text);
                }
                else ExplorerPart = 0;
            }
            if (newTab.Equals(tiStyleCreator))
            {
                ExplorerPart = 100; styleCreatorUC.UpdateLLMVisuals(); focusControl?.GotTheFocus(styleCreatorUC.iPicker, null);
                if (!Directory.Exists(styleCreatorUC.iPicker.tbImageDepot.Text))
                {
                    string wf = opts.composer.ImageDepotFolder;
                    if (Directory.Exists(wf))
                    {
                        dirTreeUC.CatchAFolder(wf); styleCreatorUC.iPicker.tbImageDepot.Text = wf;
                    }
                }
            }
            if (newTab.Equals(tiViewer)) // for now that is the best way I can think of, subject to more poundering...
            {
                bool bb = false;
                // shows different iDepots depending where the control is coming from (oldTab)
                if (oldTab.Equals(tiComposer))
                    bb |= viewerUC.ShowImageDepot(nextDepotFolder(queryUC.tbImageDepot.Text)); // auto show generated img
                if (oldTab.Equals(tiDepotMaster) && (Utils.comparePaths(depotMaster.iPickerA.tbImageDepot.Text, viewerUC.tbImageDepot.Text) || 
                    Utils.comparePaths(depotMaster.iPickerB.tbImageDepot.Text, viewerUC.tbImageDepot.Text)))
                    bb |= viewerUC.ShowImageDepot(nextDepotFolder(viewerUC.tbImageDepot.Text)); // auto show updated depot
                if (oldTab.Equals(tiUtils) && importUtilUC.iDepot != null)
                    bb |= viewerUC.ShowImageDepot(nextDepotFolder(importUtilUC.tbImageDepot.Text)); // auto show imported img
                if (!bb) bb |= viewerUC.ShowImageDepot(nextDepotFolder(viewerUC.tbImageDepot.Text));
                ExplorerPart = queryUC.status.Equals(Status.Scanning) ? 50 : 100;
                dirTreeUC.CatchAFolder(viewerUC.tbImageDepot.Text);
                focusControl.GotTheFocus(viewerUC, null); // unknown why it needs to be done from code
                viewerUC.activeView.selectedIndex = 0;
            }
            if (newTab.Equals(tiDepotMaster))
            {
                ExplorerPart = queryUC.status.Equals(Status.Scanning) ? 50 : 100;
                MarkMask.Value = "";
            }
            if (newTab.Equals(tiUtils))
            {
                ExplorerPart = queryUC.status.Equals(Status.Scanning) ? 50 : 100;
                if (focusControl.ifc != null)
                {
                    if (focusControl.ifcName.Equals("import"))
                        dirTreeUC.CatchAFolder(importUtilUC?.tbImageDepot.Text);
                    if (focusControl.ifcName.Equals("export"))
                        dirTreeUC.CatchAFolder(exportUtilUC?.iPicker?.tbImageDepot.Text);
                    Utils.DelayExec(100, () => { exportUtilUC?.iPicker?.tbImageDepot.Focus(); }); 
                }
                MarkMask.Value = "";
            }
            if (newTab.Equals(tiSMacro))
            {
                ExplorerPart = 0;
            }
            if (oldTab == tiViewer) viewerUC.RefreshDepotFileWithChanges(); // refresh the desc. file
            if (!(e is null)) e.Handled = true;
        } // tabControl_SelectionChanged
        protected void Active(string path)
        {
            if (focusControl is null) { opts.Log("Error: no focused component"); return; }
            if (focusControl.ifc is null) { opts.Log("Error: no focused component"); return; }
            focusControl.ifc.textFolder.Text = path; Utils.DoEvents(); Utils.Sleep(100);
        }
        private void imgAbout_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (Utils.isNull(aboutWin)) aboutWin = new AboutWin();
            aboutWin.ShowDialog();
        }
        private void gridSplitLeft_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!Utils.isNull(sender)) opts.layout.LogColWaveSplit = !opts.layout.LogColWaveSplit;
            if (opts.layout.LogColWaveSplit)
            {
                gridSplitLeft.Visibility = Visibility.Visible;
                gridSplitLeft2.Visibility = Visibility.Collapsed;
                tabControl.Margin = new Thickness(17, 0, 0, 0);
            }
            else
            {
                gridSplitLeft2.Visibility = Visibility.Visible;
                gridSplitLeft.Visibility = Visibility.Collapsed;
                tabControl.Margin = new Thickness(7, 0, 0, 0);
            }
        }
        private void MainWindow1_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    string fld = "";
                    if (sender.Equals(queryUC.tbImageDepot) && tabControl.SelectedItem.Equals(tiComposer)) fld = queryUC.tbImageDepot.Text;
                    if (sender.Equals(viewerUC.tbImageDepot) && tabControl.SelectedItem.Equals(tiViewer)) fld = viewerUC.tbImageDepot.Text;
                    if (sender.Equals(importUtilUC.tbImageDepot) && tabControl.SelectedItem.Equals(tiUtils)) fld = importUtilUC.tbImageDepot.Text;
                    if (sender.Equals(exportUtilUC.iPicker.tbImageDepot) && tabControl.SelectedItem.Equals(tiUtils)) fld = exportUtilUC.iPicker.tbImageDepot.Text;
                    if (SctUtils.checkImageDepot(fld) > 0) dirTreeUC.CatchAFolder(fld);
                    break;
            }
        }
        private void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            string sPath = dirTreeUC.selectedPath;
            dirTreeUC.refreshTree(); dirTreeUC.CatchAFolder(sPath);
        }
        private void MainWindow1_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key.Equals(Key.F1))
            {
                TabItem ti = tabControl.SelectedItem as TabItem;
                string activeTab = (ti is null) ? "" : ti.Name;
                string pg = "";
                switch (activeTab)
                {
                    case "tiComposer": pg = "composer";
                        if (queryUC.cuePoolUC.tabControl.SelectedIndex == 2) pg = "ext-collections";
                        if (queryUC.cuePoolUC.tabControl.SelectedIndex == 4) pg = "cues";
                        break;
                    case "tiViewer": pg = "viewer";
                        break;
                    case "tiDepotMaster": pg = "depot-master";
                        break;
                    case "tiUtils": pg = "import-export";
                        break;
                    case "tiSMacro": pg = "environment/smacro";
                        break;
                }
                if (pg != "") pg = "?pg=" + pg;
                if (sender.Equals(MainWindow1)) Utils.CallTheWeb("https://scripthea.com" + pg);
                e.Handled = true; return;
            }
            if (tabControl.SelectedItem.Equals(tiComposer))
            {
                if (e.Key.Equals(Key.Pause) && queryUC.showAPI)
                {
                    if (queryUC.API.activeAPI.userControl is SDiffusionUC)
                    {
                        SDiffusionUC sdUC = (queryUC.API.activeAPI.userControl as SDiffusionUC);
                        if (sdUC != null) sdUC.tempRegulator.Paused = !sdUC.tempRegulator.Paused;
                    }                         
                    e.Handled = true;
                } 
            }
            if (tabControl.SelectedItem.Equals(tiViewer))
            {
                if (viewerUC is null) return;
                if (e.Key.Equals(Key.F11)) { viewerUC.animation = true; e.Handled = true; }
                if (e.Key.Equals(Key.Escape)) { viewerUC.animation = false; e.Handled = true; }
                if (e.Key.Equals(Key.F5))
                {
                    string tbi = viewerUC.tbImageDepot.Text.Trim();
                    viewerUC.Refresh(true, tbi.Equals("") ? viewerUC.emptyText : tbi); e.Handled = true;                
                }
            }
            if (tabControl.SelectedItem.Equals(tiDepotMaster))
            {
                if (e.Key.Equals(Key.F5) && depotMaster.activePicker != null) 
                    { depotMaster.activePicker.Refresh(true, depotMaster.activePicker.tbImageDepot.Text); e.Handled = true; }
            }
        }
        private void btnPreferences_Click(object sender, RoutedEventArgs e)
        {
            bool scm = opts.composer.ShowCueMeta;
            preferencesWindow.ShowWindow(tabControl.SelectedIndex, dirTreeUC.history);
            if (scm != opts.composer.ShowCueMeta) queryUC.cuePoolUC.UpdateShowMeta(opts.composer.ShowCueMeta);
            if (tabControl.SelectedItem == tiComposer)
                if (queryUC.tcModScanPre.SelectedItem == queryUC.tiScanPreview)
                    if (queryUC.previewUC.fashionUC.fashionMode == preview.FashioningUC.FashionModeTypes.ask_llm) queryUC.previewUC.UpdateLLMVisuals();
            if (tabControl.SelectedItem == tiStyleCreator) styleCreatorUC.UpdateLLMVisuals();
            pythonSwitch();
        }
        private void tbImageDepot_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                string[] sa = tbImageDepot.Text.Split('>');
                if (sa.Length != 2) return;
                dirTreeUC.CatchAFolder(sa[1].Trim());
            }
        }
        private void depotMaster_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            colMasterWidth.MaxWidth = gridIDMaster.ActualWidth - 5;
        }
        private void gridSplitLeft2_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        {
            if (ExplorerPart > 50 || imgLast.Source is null) return;
            double rt = imgLast.Source.Height / imgLast.Source.Width;
            rowLogImage.Height = new GridLength(pnlLog.ActualWidth * rt);
        }
    }
} 
