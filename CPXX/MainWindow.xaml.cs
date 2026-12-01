using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Data;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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
using System.Xml;

namespace CPXX
{
    public class FileDefine
    {
        public string file_type;
        public string file_pattern;
        public Regex file_regex;
        public string file_parser;
        public string file_description;
        public List<BlockDefine> blockDefines;

        public FileDefine()
        {
            blockDefines = new List<BlockDefine>();
        }
    }

    public class BlockDefine
    {
        public string header;
        public string name;
        public int frozencolumncount;

        public bool drop; // 是否丢弃，无效行列

        public List<FileCol> file_cols;

        public BlockDefine()
        {
            header = string.Empty;
            name = string.Empty;
            frozencolumncount = 0;
            drop = false;
            file_cols = new List<FileCol>();
        }
    }

    public class FileCol
    {
        public string col_no;
        public string col_name;
        public string col_name_eng;
        public string col_type;
        public int col_length;
        public int col_scale;
        public bool col_canfilter;
        public bool col_hidden;
        public string col_comments;
        public Encoding col_encoding;

        public FileCol(string colNo, string colName, string colTypeDesc, bool colFilter=false, bool colHidden=false)
        {
            col_no = colNo;
            col_name = colName;

            col_type = colTypeDesc.Substring(0, 1); //C6 N19(2) A20-数字型字符串
            int indexLeft = colTypeDesc.Replace("（", "(").IndexOf("(");  // 全角的保护下
            int indexRight = colTypeDesc.Replace("）", ")").IndexOf(")");

            if (indexLeft != -1)
            {
                col_length = int.Parse(colTypeDesc[1..indexLeft]);
                col_scale = int.Parse(colTypeDesc[(indexLeft + 1)..indexRight]);
            } 
            else
            {
                col_length = int.Parse(colTypeDesc[1..]);
                col_scale = 0;
            }

            col_canfilter = colFilter;
            col_hidden = colHidden;
            col_comments = string.Empty;
        }

    }

    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            dataGrids = new[] { dataGrid, dataGrid2, dataGrid3, dataGrid4, dataGrid5 };

            // tabitem先都隐藏起来
            foreach (Object o in tbcBlock.Items)
            {
                (o as TabItem).Visibility = Visibility.Hidden;
            }

            //使用CodePagesEncodingProvider去注册扩展编码。
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            // 加载文件格式定义
            LoadDefine();

            //sbVersion.Content = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString();
            sbVersion.Content = System.Diagnostics.FileVersionInfo.GetVersionInfo(System.Reflection.Assembly.GetExecutingAssembly().Location).FileVersion;

        }

        // 保存文件格式定义，单例
        private static readonly List<FileDefine> fileDefines = new();

        // 保存数据条目，单例
        private static Dictionary<BlockDefine, List<ExpandoObject>> blDict = new();

        // 保存文件读取解析器，单例工厂
        private static readonly ParserFactory parserFact = new();

        // 数据展示控件，和解析出来的 block 按顺序对应
        private DataGrid[] dataGrids;

        // 文件索引
        private FileDefine fdefine;

        // 正在解析，防止解析期间重复触发
        private bool isLoading;

        private void LoadDefine()
        {
            XmlDocument doc = new();
            XmlReaderSettings sett = new();
            sett.IgnoreComments = true;
            sett.IgnoreWhitespace = true;
            XmlReader reader = XmlReader.Create("FileDefine.xml", sett);
            doc.Load(reader);

            Encoding encGBK = Encoding.GetEncoding("GBK"); ;
            XmlNode xn = doc.SelectSingleNode("files");
            foreach (XmlNode fl in xn.ChildNodes)  // 遍历file
            {
                FileDefine fdefine = new();
                fdefine.file_type = fl.Attributes["type"].InnerText;
                fdefine.file_pattern = fl.Attributes["pattern"].InnerText;
                fdefine.file_regex = new Regex(fdefine.file_pattern); // 预编译，避免每次打开文件都重新匹配编译
                fdefine.file_parser = fl.Attributes["parser"].InnerText;

                fdefine.file_description = fl.Attributes["description"] != null ? fl.Attributes["description"].InnerText: string.Empty;

                foreach (XmlNode x in fl.ChildNodes) // 遍历block
                {
                    BlockDefine bdefine = new();

                    bdefine.header = x.Attributes["header"] !=null ? x.Attributes["header"].InnerText: string.Empty;
                    bdefine.name = x.Attributes["name"] != null ? x.Attributes["name"].InnerText : string.Empty;
                    bdefine.frozencolumncount = x.Attributes["frozencolumncount"] != null ? int.Parse(x.Attributes["frozencolumncount"].InnerText) : 0;
                    bdefine.drop = x.Attributes["drop"] != null && x.Attributes["drop"].InnerText == "1";

                    string colName;
                    XmlNode fn = x.SelectSingleNode("fields");
                    foreach (XmlNode f in fn.ChildNodes) // 遍历field
                    {
                        // 字段名称中不能出现/，datagrid会当成路径查找资源，处理下fjy中 T-1日基金收益/基金净值 这种列名
                        colName = f.Attributes["name"].InnerText.Replace("/", "");

                        FileCol col = new(f.Attributes["no"].InnerText, colName, f.Attributes["type"].InnerText);

                        col.col_name_eng = f.Attributes["name_eng"] != null ? f.Attributes["name_eng"].InnerText : string.Empty;
                        col.col_hidden = f.Attributes["hidden"] != null && f.Attributes["hidden"].InnerText == "1";
                        col.col_canfilter = f.Attributes["filter"] != null && f.Attributes["filter"].InnerText == "1";
                        col.col_encoding = encGBK;
                        if (f.Attributes["encoding"] != null)
                        {
                            if(f.Attributes["encoding"].InnerText == "UTF-16LE")
                            {
                                col.col_encoding = Encoding.Unicode;
                            }
                        }

                        bdefine.file_cols.Add(col);
                    }
                    
                    fn = x.SelectSingleNode("comments"); // 遍历注释
                    foreach (XmlNode f in fn.ChildNodes)
                    {
                        FileCol col = bdefine.file_cols.Find(col => { return col.col_no == f.Attributes["no"].InnerText; });
                        col.col_comments = f.Attributes["comments"].InnerText;
                    }

                    fdefine.blockDefines.Add(bdefine);
                }
               
                fileDefines.Add(fdefine);
            }
            reader.Close();
        }

        private async Task LoadFileAsync(string filename)
        {
            if (isLoading)
            {
                return;
            }

            if (!File.Exists(filename))
            {
                tbFile.Text = "文件不存在！";
                return;
            }

            // 判断文件类型，正则表达式匹配适配是哪个定义
            string shortname = System.IO.Path.GetFileName(filename);
            fdefine = fileDefines.Find(f => { return f.file_regex.IsMatch(shortname); });

            if (fdefine == null)
            {
                tbFile.Text = "不支持的文件类型！";
                return;
            }

            // 界面初始化
            isLoading = true;
            btnFile.IsEnabled = false;
            sbSetInfo.Visibility = Visibility.Hidden;
            tbFilterText.IsEnabled = false;
            sbError.Content = string.Empty;
            tbcBlock.SelectedIndex = -1;

            // tabitem先都隐藏起来
            foreach (Object o in tbcBlock.Items)
            {
                (o as TabItem).Visibility = Visibility.Hidden;
                (o as TabItem).Header = "数据";
            }
            
            IParser parser = parserFact.GetParser(fdefine.file_parser);
            if (parser == null)
            {
                sbError.Content = "未识别的文件解析器！";
                btnFile.IsEnabled = true;
                isLoading = false;
                return;
            }

            // 后台解析，完成后再回到UI线程赋值，避免大文件卡界面
            Dictionary<BlockDefine, List<ExpandoObject>> parsed = new();
            try
            {
                await Task.Run(() => parser.ParseFile(filename, fdefine, parsed));
            }
            catch (Exception e)
            {
                sbError.Content = e.Message;
                btnFile.IsEnabled = true;
                isLoading = false;
                return;
            }

            // 解析结果整体替换，避免界面线程和后台线程同时访问同一个字典
            blDict = parsed;

            // 构建tabcontrol和datagrid视图，超过5个提示下
            if (blDict.Count > tbcBlock.Items.Count)
            {
                MessageBox.Show("文件区块过多，请反馈给作者修改程序支持！");
                btnFile.IsEnabled = true;
                isLoading = false;
                return;
            }

            int i = 0;
            foreach (BlockDefine bd in blDict.Keys)
            {
                TabItem ti = tbcBlock.Items[i] as TabItem;
                ti.Visibility = Visibility.Visible;
                ti.Tag = bd;

                // block有名字显示名字，没名字显示分割头字符串；单文件没有分割头，显示文件信息
                if (!string.IsNullOrEmpty(bd.name))
                {
                    ti.Header = bd.name;
                }
                else if (!string.IsNullOrEmpty(bd.header))
                {
                    ti.Header = bd.header;
                }
                else if (!string.IsNullOrEmpty(fdefine.file_description))
                {
                    ti.Header = fdefine.file_description;
                }
                else if (!string.IsNullOrEmpty(fdefine.file_type))
                {
                    ti.Header = fdefine.file_type;
                }

                DataGrid dg = dataGrids[i];
                dg.Tag = bd; 
                dg.ItemsSource = blDict[bd];
                i++;

                BlockDefine bdefine = bd;
                // 定义头
                dg.Columns.Clear();
                dg.FrozenColumnCount = bdefine.frozencolumncount;
                string colName;
                foreach (FileCol c in bdefine.file_cols)
                {
                    if (c.col_hidden)
                    {
                        continue;
                    }

                    colName = c.col_name;

                    dg.Columns.Add(new DataGridTextColumn
                    {
                        Header = colName, // 防止 _ 被转义为快捷键
                        Binding = new Binding(colName),
                        // 字符串左对齐，数字型右对齐
                        ElementStyle = (c.col_type == "C" ? Resources["dgCellLeft"] : Resources["dgCellRight"]) as Style
                    });
                }

            }

            // 统计总记录数
            int sumCount = 0;
            foreach(BlockDefine bd in blDict.Keys)
            {
                sumCount += blDict[bd].Count;
            }
            sbiInfo.Content = string.Format("文件记录数：{0}", sumCount);

            // 多个集合才需要显示集合记录
            if (blDict.Count > 1)
            {
                sbSetInfo.Visibility = Visibility.Visible;
            }
            tbcBlock.SelectedIndex = 0;
            TbcBlock_SelectionChanged(tbcBlock, null);
            btnFile.IsEnabled = true;
            isLoading = false;
        }

        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            await LoadFileAsync(tbFile.Text);
        }

        private async void MenuItem_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog openFileDialog = new();
            openFileDialog.Filter = "txt files (*.txt)|*.txt|All files (*.*)|*.*";
            if (openFileDialog.ShowDialog() == false)
            {
                return;
            }

            tbFile.Text = openFileDialog.FileName;
            await LoadFileAsync(tbFile.Text);
        }

        private void TbFilterText_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
            {
                return;
            }
         
            BlockDefine bdefine = (tbcBlock.SelectedItem as TabItem).Tag as BlockDefine;

            System.ComponentModel.ICollectionView cvs = CollectionViewSource.GetDefaultView(blDict[bdefine]);
            if (cvs != null && cvs.CanFilter)
            {
                cvs.Filter = OnFilterApplied;
            }
        }

        private bool OnFilterApplied(object obj)
        {
            BlockDefine bdefine = (tbcBlock.SelectedItem as TabItem).Tag as BlockDefine;

            if (obj is ExpandoObject)
            {
                IDictionary<string, object> item = (IDictionary<string, object>)obj;
                foreach (FileCol c in bdefine.file_cols)
                {
                    // 可过滤列可能在文件里不存在（OFD 非必填）或同时配置了 hidden，不能直接索引
                    if (c.col_canfilter
                        && item.TryGetValue(c.col_name, out object value)
                        && value?.ToString()?.Contains(tbFilterText.Text) == true)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void DataGrid_SelectedCellsChanged(object sender, SelectedCellsChangedEventArgs e)
        {
            if (e.AddedCells == null || e.AddedCells.Count == 0)
            {
                return;
            }

            if (((sender as DataGrid)?.Tag as BlockDefine) is not BlockDefine bdefine)
            {
                return;
            }

            string header = e.AddedCells[0].Column.Header.ToString();
            FileCol col = bdefine.file_cols.Find(col => { return col.col_name == header; });
            if (col == null)
            {
                return;
            }

            rbInfo.Document.Blocks.Clear();
            if (col.col_comments != null)
            {
                rbInfo.AppendText(col.col_comments);
            }
        }

        private void TbcBlock_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if ((sender as TabControl).SelectedItem == null)
            {
                return;
            }

            if (((sender as TabControl).SelectedItem as TabItem).Tag is not BlockDefine bdefine)
            {
                return;
            }

            // 没有列启用了filter属性，不支持过滤
            bool canFilter = bdefine.file_cols.Exists(c => { return c.col_canfilter; });
            tbFilterText.IsEnabled = canFilter;
            sbSetInfo.Content = string.Format("集合记录数：{0}", blDict[bdefine].Count);
        }

        private void TbcBlock_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Link;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        private async void TbcBlock_Drop(object sender, DragEventArgs e)
        {
            var fileName = ((System.Array)e.Data.GetData(DataFormats.FileDrop)).GetValue(0).ToString();
            tbFile.Text = fileName;
            await LoadFileAsync(tbFile.Text);
        }
    }
}
