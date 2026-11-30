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
using Newtonsoft.Json.Converters;
using Path = System.IO.Path;
using UtilsNS;
using Newtonsoft.Json.Linq;
using scripthea.options;

namespace scripthea.SD_params
{
    /// <summary>
    /// Interaction logic for SololinePrmUC.xaml
    /// </summary>
    public partial class EditCftmUC : UserControl
    {
        public EditCftmUC()
        {
            InitializeComponent();
        }
        Options opts;
        public void Init(ref Options _opts)
        {
            opts = _opts;
            dFactors = new OrderedDictionary<string, Dictionary<string, object>>(); // declared/user
            iFactors = new OrderedDictionary<string, Dictionary<string, object>>(); // inside the workflow
        }
        private void Log(string txt)
        {
            Utils.log(rtbLog, txt);
        }
        public string filepath { get; private set; }
        public OrderedDictionary<string, Dictionary<string, object>> dFactors { get; private set; } // all declared 
        public OrderedDictionary<string, Dictionary<string, object>> iFactors { get; private set; } // all used
        private List<string> iOrder;
        private Dictionary<string, object> header;
        protected (bool, string) registerFactor(string factorStr)
        {
            try
            {           
                string[] fs = factorStr.Trim().Split('=');
                if (fs.Length != 2) return (false, "");
                if (!Utils.IsValidVarName(fs[0]) || iFactors.ContainsKey(fs[0])) return (false, fs[0]);
                if (!VisualHelper.TryDeserialize<Dictionary<string, object>>(fs[1], out Dictionary<string, object> dct)) return (false, fs[0]);
                if (!dct.ContainsKey("type")) return (false, fs[0]);
                if (!Enum.TryParse(dct["type"].ToString(), false, out ParamType resultType)) return (false, fs[0]);
                if (!dct.ContainsKey("title")) return (false, fs[0]);
                dFactors.Add(fs[0], dct);
                lbDeclared.Items.Add(new ListBoxItem() { Content = fs[0] + "->" + resultType.ToString() });
                return (true, fs[0]);
            }
            catch (Exception e) { Log("Error: in register " + factorStr+"\n"+ e.Message); return (false, ""); }
        }
        private void lbi_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is ListBoxItem lbi)) return;
            string[] sa = lbi.Content.ToString().Split('-');
            if (sa.Length != 2) return;
            if (!VisualHelper.SelectText(rtbCftm, "$" + sa[0] + "$"))
            {
                // Clear previous selection
                TextPointer caret = rtbCftm.CaretPosition;
                rtbCftm.Selection.Select(caret, caret);
                Utils.log(rtbLog, "<"+sa[0] + "> not found in tmpl", Brushes.Tomato);
            }
        }
        private void HighlightFactors()
        {
            lbInside.Items.Clear(); ListBoxItem lbi = null; //rtbLog.Document.Blocks.Clear();
            foreach (var pair in SDsideComfy.iParams)
            {
                if (VisualHelper.ColourText(rtbCftm, "$" + pair.Key + "$", Brushes.Blue) > 0)
                {
                    lbi = new ListBoxItem { Content = pair.Key + "->" + pair.Value["type"].ToString(), Foreground = Brushes.Blue };
                    lbi.MouseDoubleClick += lbi_MouseDoubleClick;
                    lbInside.Items.Add(lbi); iFactors.Add(pair.Key, pair.Value);
                }
                else
                {
                    lbi = new ListBoxItem { Content = pair.Key + "->" + pair.Value["type"].ToString(), Foreground = Brushes.DimGray };
                    lbi.MouseDoubleClick += lbi_MouseDoubleClick;
                    lbInside.Items.Add(lbi);
                }
            }
            lbInside.Items.Add(new Separator { Margin = new Thickness(4, 3, 4, 3), HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch, IsHitTestVisible = false, Focusable = false });
            foreach (var pair in dFactors)
                if (VisualHelper.ColourText(rtbCftm, "$" + pair.Key + "$", Brushes.LimeGreen) > 0 && !iFactors.ContainsKey(pair.Key))
                {
                    lbi = new ListBoxItem { Content = pair.Key + "->" + pair.Value["type"].ToString(), Foreground = Brushes.LimeGreen };
                    lbi.MouseDoubleClick += lbi_MouseDoubleClick;
                    lbInside.Items.Add(lbi); iFactors.Add(pair.Key, pair.Value);
                }
                else
                {
                    lbi = new ListBoxItem { Content = pair.Key + "->" + pair.Value["type"].ToString(), Foreground = Brushes.DimGray };
                    lbi.MouseDoubleClick += lbi_MouseDoubleClick;
                    lbInside.Items.Add(lbi);
                }
        }
        public void Clear()
        {
            rtbCftm.Document.Blocks.Clear(); 
            dFactors.Clear(); lbDeclared.Items.Clear(); iFactors.Clear(); dFactors.Clear(); lbInside.Items.Clear();
        }
        public int FindInList(List<string> ls, string target)
        {
            for (int i = 0; i < ls.Count; i++)
                if (ls[i].Contains(target)) return i;
            return -1;
        }
        public bool CheckJson(string json, out string error)
        {
            try
            {
                JToken.Parse(json);
                error = null;
                return true;
            }
            catch (JsonReaderException ex)
            {
                error = ex.Message;
                return false;
            }
        }
        public bool Validate(List<string> ls) // false on critical error
        {
            Clear(); if (ls is null) return false;
            bool success = true; iOrder = new List<string>(); bool bb; string fctName; List<string> json = new List<string>();
            try
            {
                foreach (string line in ls)
                {
                    SolidColorBrush clr = Brushes.Black;
                    if (line.StartsWith("##")) { Utils.log(rtbCftm, line, Brushes.Navy); continue; }
                    if (line.StartsWith("#{"))
                    {
                        header = JsonConvert.DeserializeObject<Dictionary<string, object>>(line.TrimStart('#'));
                        if (header.ContainsKey("order")) iOrder = (header["order"] as JArray)?.ToObject<List<string>>() ?? new List<string>();
                        Utils.log(rtbCftm, line, Brushes.Maroon); continue;
                    }
                    if (line.StartsWith("#"))
                    {
                        (bb, fctName) = registerFactor(line.TrimStart('#'));
                        if (SDsideComfy.iParams.ContainsKey(fctName)) { clr = Brushes.Red; Log("Error: reserved name <" + fctName + "> at: " + line); success = false; }
                        else
                        {
                            if (bb)
                            {
                                if (FindInList(ls, "$" + fctName + "$") > -1) clr = Brushes.LimeGreen;
                                else clr = Brushes.DarkSlateGray;
                            }
                            else { clr = Brushes.Red; Log("Error: at " + line); success = false; }
                        }
                    }
                    Utils.log(rtbCftm, line, clr);
                    if (!line.StartsWith("#")) json.Add(line);
                }
            
            if (FindInList(ls, "$positive$") == -1) { Log("Error: $positive$ (prompt) factor is mandatory!"); success = false; }
            string sjson = string.Join("\n", json).Replace("$", "\"");
            if (!CheckJson(sjson, out string error)) { Log("Invalid JSON: " + error); success = false; }
            }
            catch(Exception e) { Utils.errorMessage(e.Message); return false; }
            GoToTop();
            HighlightFactors();
            return success;
        }
        private void GoToTop()
        {
            Utils.DoEvents();
            rtbCftm.Focus();
            rtbCftm.CaretPosition = rtbCftm.Document.ContentStart;
            rtbCftm.ScrollToHome();
        }
        public bool LoadCftm(string filename) // in templates folder
        {
            rtbCftm.Document.Blocks.Clear(); filepath = Path.Combine(opts.engine.ComfyTemplateFolder, filename);
            var ls = Utils.readList(filepath, false); 
            if (!(ParentWindow() is null)) ParentWindow().Title = "  ComfyUI Scripthea Template: " + filename;
            return Validate(ls);
        }
        private void btnValidate_Click(object sender, RoutedEventArgs e)
        {
            var ls = VisualHelper.GetRichLines(rtbCftm); 
            if (Validate(ls)) Log("There are no critical errors.");
            else Log("Error: There is a critical error(s).");
        }
        private void SaveAs(string fpath)
        {
            var ls = VisualHelper.GetRichLines(rtbCftm);
            if (!Validate(ls))
            { if (!Utils.ConfirmationMessageBox("The template contains a critical error(s).\nDo you still wish to save it?")) return; }
            Utils.writeList(filepath, ls, false);
        }
        private void btnSaveClose_Click(object sender, RoutedEventArgs e)
        {
            SaveAs(filepath);
            btnJustClose_Click(sender, e);
        }
        private void btnSaveAsClose_Click(object sender, RoutedEventArgs e)
        {
            string filename = new InputBox("Template filename in the template folder", Path.GetFileName(filepath), "").ShowDialog();
            filepath = Path.Combine(opts.engine.ComfyTemplateFolder, filename);
            SaveAs(filepath);
            btnJustClose_Click(sender, e);
        }
        protected Window ParentWindow()
        {
            if (Parent is Grid grid)
                if (grid.Parent is Window wnd1) return wnd1;
            if (Parent is Window wnd2) return wnd2;
            return null;
        }
        private void btnJustClose_Click(object sender, RoutedEventArgs e)
        {
            bool? bb = sender.Equals(btnSaveClose) || sender.Equals(btnSaveAsClose); 
            ParentWindow().DialogResult = bb; ParentWindow().Close(); 
        }

    }
}
