using System;
using System.Collections.Generic;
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
using Microsoft.WindowsAPICodePack.Dialogs;
using scripthea.options;
using scripthea.visualComps;

namespace scripthea.SD_params
{
    public enum ParamType { None, Bool, Int, Long, Double, String, Filename, Multiline, Combo } 
    /// <summary>
    /// Interaction logic for UniPrmUC.xaml
    /// </summary>
    public partial class UniPrmUC : UserControl
    {
        public UniPrmUC()
        {
            InitializeComponent();
        }
        protected Dictionary<ParamType, Grid> prmDict;
        protected (double, double) GetMinMax(string ss) // min..max
        {
            string[] sa = ss.Trim().Replace("..",":").Split(':');
            if (sa.Length != 2) return (Double.NaN, Double.NaN);
            return (Convert.ToDouble(sa[0]), Convert.ToDouble(sa[1]));
        }
        public ParamType currType { get; private set; } 
        private bool quiet = false;
        public UniPrmUC(ParamType prmType, string title, object inside)
        {
            InitializeComponent(); currType = ParamType.None;
            prmDict = new Dictionary<ParamType, Grid>();
            foreach (ParamType paramType in Enum.GetValues(typeof(ParamType)))
            {
                if (paramType.Equals(ParamType.None)) continue;
                string ss = "gd" + paramType.ToString();
                Grid grid = this.FindName(ss) as Grid;
                if (grid is null) return;
                prmDict.Add(paramType, grid);
                if (paramType.Equals(prmType)) { grid.Visibility = Visibility.Visible; currType = paramType; }
                else grid.Visibility = Visibility.Collapsed;                
            }
            double min = 1; double max = 2000;
            switch (currType)
            {
                case ParamType.Bool:
                    chkBool.Content = title; 
                    break;
                case ParamType.Int:                   
                    if (inside is string si)
                        (min, max) = GetMinMax(si);
                    nsInt.Init(title, 2*(int)min, (int)min, (int)max);
                    nsInt.OnValueChanged += new NumericSliderUC.ValueChangedHandler(ValueChanged); 
                    break;
                case ParamType.Long:
                    lbLong.Content = title; 
                    break;
                case ParamType.Double:
                    if (inside is string sd)
                        (min, max) = GetMinMax(sd);
                    nsDouble.Init(title, 2 * min, min, max);
                    nsDouble.OnValueChanged += new DoubleSliderUC.ValueChangedHandler(ValueChanged);
                    break;
                case ParamType.String:
                    lbString.Content = title;
                    break;
                case ParamType.Filename:
                    lbFilename.Content = title;
                    break;
                case ParamType.Multiline:
                    gbMultiline.Header = title;
                    break;
                case ParamType.Combo:
                    lbCombo.Content = title;
                    cbCombo.Items.Clear();
                    if (inside is string[] sa)
                        foreach (string s in sa) cbCombo.Items.Add(s);
                    break;
            }
        }
        public void AdjustWith()
        {
            switch (currType)
            {
                case ParamType.Bool:                    
                case ParamType.Int:
                case ParamType.Long:
                case ParamType.Double:
                case ParamType.Multiline:
                case ParamType.Combo:
                    break;
                case ParamType.String:
                    double ws = ActualWidth - lbString.ActualWidth - 30; if (ws > 100) tbString.MaxWidth = ws;
                    break;
                case ParamType.Filename:
                    double wf =  ActualWidth - lbFilename.ActualWidth - btnBrowse.ActualWidth - 30; if (wf > 100) tbFilename.MaxWidth = wf;
                    break;
             }
        }
        protected Options opts;
        public void Init(ref Options _opts) // very optional
        {
            opts = _opts;
        }
        public object Value
        {
            get { 
                switch (currType)
                {
                    case ParamType.Bool:
                        return chkBool.IsChecked.Value;
                    case ParamType.Int:
                        return nsInt.Value;
                    case ParamType.Long:
                        if (Int64.TryParse(tbLog.Text, out long lng)) return lng;
                        else return (long)0;
                    case ParamType.Double:
                        return nsDouble.Value;
                    case ParamType.String:
                        return tbString.Text.Trim();
                    case ParamType.Filename:
                        return tbFilename.Text.Trim();
                    case ParamType.Multiline:
                        return tbMultiline.Text.Trim();
                    case ParamType.Combo: // item string
                        if (cbCombo.SelectedItem is null)
                            if (cbCombo.Items.Count > 0) cbCombo.SelectedIndex = 0;
                        if (cbCombo.SelectedItem is ComboBoxItem cbi) return cbi.Content.ToString().Trim();
                        else
                        {
                            if (cbCombo.SelectedItem is string cbis) return cbis.Trim();
                            else return "";
                        }
                    default: return null;
                }                
            }
            set
            {
                switch (currType)
                {
                    case ParamType.Bool:
                        if (Boolean.TryParse(value.ToString(), out bool bb)) chkBool.IsChecked = bb;
                        break;
                    case ParamType.Int:
                        if (Int32.TryParse(value.ToString(), out int k)) nsInt.Value = k;
                        break;
                    case ParamType.Long:
                        if (Int64.TryParse(value.ToString(), out long l)) tbLog.Text = l.ToString();
                        else tbLog.Text = "0";
                        break;
                    case ParamType.Double:
                        if (Double.TryParse(value.ToString(), out double d)) nsDouble.Value = d;
                        break;
                    case ParamType.String:
                        tbString.Text = value.ToString();
                        break;
                    case ParamType.Filename:
                        tbFilename.Text = value.ToString();
                        break;
                    case ParamType.Multiline:
                        tbMultiline.Text = value.ToString();
                        break;
                    case ParamType.Combo: // by item string
                        if (!(value is string cs)) return;
                        int j = 0;
                        foreach (string si in cbCombo.Items)
                            if (si.Equals(cs, StringComparison.InvariantCultureIgnoreCase)) cbCombo.SelectedIndex = j;
                            else j++;
                        break;
                }
            }
        }
        public void QuietSet(object vl)
        {
            try
            {
                quiet = true;
                Value = vl;
            }
            finally { quiet = false; } 
        }
        public delegate void ParamChangedHandler(object sender, object value);
        public event ParamChangedHandler OnParamChanged;
        protected void ParamChanged(object sender, object value)
        {
            if (OnParamChanged != null && !quiet) OnParamChanged(sender, value);
        }
        private void chkBool_Checked(object sender, RoutedEventArgs e)
        {
            ParamChanged(this, chkBool.IsChecked.Value);
        }
        private void ValueChanged(object sender, double value)
        {
            ParamChanged(this, value);
        }
        private void tbString_TextChanged(object sender, TextChangedEventArgs e)
        {
            ParamChanged(this, tbString.Text);
        }
        private void tbFilename_TextChanged(object sender, TextChangedEventArgs e)
        {
            ParamChanged(this, tbFilename.Text);
        }
        private void cbCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender != e.OriginalSource) return;
            ParamChanged(this, cbCombo.SelectedItem.ToString());
        }
        private void btnBrowse_Click(object sender, RoutedEventArgs e)
        {
            CommonOpenFileDialog dialog = new CommonOpenFileDialog();
            //dialog.InitialDirectory = SctUtils.defaultImageDepot;
            if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
            {
                tbFilename.Text = dialog.FileName;
            }
        }
        private void UserControl_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AdjustWith();
        }
    }
}
