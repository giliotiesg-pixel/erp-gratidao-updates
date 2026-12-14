using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Drawing.Printing;
using QRCoder;
namespace ArmazemGratidao {
 // Funcao escalar de normalizacao evita centenas de REPLACE aninhados no SQLite.
 [SQLiteFunction(Name="AMZG_FOLD",Arguments=1,FuncType=FunctionType.Scalar)]
 public sealed class AmzgProductsFoldFunction:SQLiteFunction {
  public override object Invoke(object[] args){
   if(args==null||args.Length==0||args[0]==null||args[0]==DBNull.Value)return "";
   return ProdutosForm.SearchFold(Convert.ToString(args[0]));
  }
 }
 public sealed class ProdutosForm:StyledDialogForm {
  static ProdutosForm(){SQLiteFunction.RegisterFunction(typeof(AmzgProductsFoldFunction));}
  readonly string db;
  readonly bool rapidInventoryMode;
  public long SelectedQuickSaleProductId {get;private set;}
  readonly DataGridView grid=new DataGridView {Dock=DockStyle.Fill,ReadOnly=false,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None};
  readonly TextBox search=new TextBox {Width=240};
  bool showInactive=false;
  readonly HashSet<long> checkedProducts=new HashSet<long>();
  readonly CheckBox selectAll=new CheckBox {Text="Selecionar todos",AutoSize=true,Padding=new Padding(3,9,3,0)};
  bool applyingColumnWidths=false;
  readonly Dictionary<string,int> savedColumnWidths=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  readonly Timer searchDelay=new Timer {Interval=550};
  string WidthSettingsPath {get{return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArmazemGratidao","produtos-colunas.txt");}}
  void LoadColumnWidths(){try{if(!System.IO.File.Exists(WidthSettingsPath))return;foreach(string line in System.IO.File.ReadAllLines(WidthSettingsPath)){int sep=line.IndexOf('=');int width;if(sep>0&&int.TryParse(line.Substring(sep+1),out width)&&width>=55&&width<=2000)savedColumnWidths[line.Substring(0,sep)]=width;}}catch{}}
  void SaveColumnWidths(){try{string dir=System.IO.Path.GetDirectoryName(WidthSettingsPath);System.IO.Directory.CreateDirectory(dir);System.IO.File.WriteAllLines(WidthSettingsPath,savedColumnWidths.Select(x=>x.Key+"="+x.Value).ToArray());}catch{}}

  const int PageSize=60;
  int currentPage=0;
  bool listVisible=true;
  bool calculateMetrics=false;
  readonly Button showList=new Button {Text="Mostrar todos",Width=130,Height=31};
  readonly Button previousPage=new Button {Text="Página anterior",Width=155,Height=33};
  readonly Button nextPage=new Button {Text="Próxima página",Width=155,Height=33};
  readonly ComboBox statusFilter=new ComboBox {Width=155,DropDownStyle=ComboBoxStyle.DropDownList};
  readonly Label info=new Label {Dock=DockStyle.Bottom,Height=32};
  readonly Label metrics=new Label {Dock=DockStyle.Top,Height=32,TextAlign=ContentAlignment.MiddleLeft};
  public ProdutosForm(string database):this(database,false){}
  public ProdutosForm(string database,bool openedFromQuickSales) {
   rapidInventoryMode=openedFromQuickSales;
   db=database;LoadColumnWidths();Text="Armazém Gratidão | Cadastro de Produtos";Width=1100;Height=720;BackColor=Color.FromArgb(229,242,255);
   grid.ScrollBars=ScrollBars.Both;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
   var working=Screen.FromControl(this).WorkingArea;Size=new Size(Math.Min(Width,working.Width),Math.Min(Height,working.Height));
   var bar=new FlowLayoutPanel {Dock=DockStyle.Top,Height=145,Padding=new Padding(8),AutoScroll=true,WrapContents=true,BackColor=Color.FromArgb(220,95,105)};
   var header=new Panel{Name="amzgProductsHeader",Dock=DockStyle.Top,Height=92,
    Padding=Padding.Empty,BackColor=Color.FromArgb(231,241,253)};
   var searchLine=new TableLayoutPanel{Name="amzgProductsSearchLine",Dock=DockStyle.Top,
    Height=47,ColumnCount=4,RowCount=1,Padding=new Padding(8,6,8,3)};
   searchLine.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,72));
   searchLine.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   searchLine.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,122));
   searchLine.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,77));
   searchLine.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   searchLine.Controls.Add(new Label{Text="Pesquisar",Dock=DockStyle.Fill,
    TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(179,33,54),
    Font=new Font("Segoe UI",9f,FontStyle.Bold)},0,0);
   search.Font=new Font("Segoe UI",10f,FontStyle.Regular);
   search.Dock=DockStyle.Fill;search.Margin=new Padding(0,0,5,0);
   searchLine.Controls.Add(search,1,0);
   var searchButton=new Button{Name="amzgProductsSearchButton",Text="Buscar",
    Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(22,75,160),
    ForeColor=Color.White,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
   searchButton.FlatAppearance.BorderSize=0;
   searchButton.Click+=(sender,args)=>{searchDelay.Stop();currentPage=0;LoadProducts();};
   searchLine.Controls.Add(searchButton,3,0);
   var searchBar=new FlowLayoutPanel{Name="amzgProductsActionBar",Dock=DockStyle.Bottom,
    Height=43,Padding=new Padding(7,3,4,2),BackColor=Color.FromArgb(217,233,251),
    AutoScroll=true,WrapContents=false};
   statusFilter.Items.AddRange(new object[]{"Todos","Ativos","Inativos","Sem estoque","Estoque baixo","Vencidos","Vencendo em 30 dias"});statusFilter.SelectedIndex=0;statusFilter.SelectedIndexChanged+=(s,e)=>{currentPage=0;LoadProducts();};bar.Controls.Add(statusFilter);
   showList.Click+=(s,e)=>{searchDelay.Stop();search.Clear();currentPage=0;statusFilter.SelectedIndex=0;grid.Visible=true;LoadProducts();search.Focus();};bar.Controls.Add(showList);
   var find=new Button {Text="Pesquisar",Width=100,Height=33};find.Click+=(s,e)=>{currentPage=0;LoadProducts();};bar.Controls.Add(find);
   var add=new Button {Text="Cadastrar Produto",Width=150,Height=33};add.Click+=(s,e)=>InsertProduct();bar.Controls.Add(add);
   var edit=new Button {Text="Editar selecionado",Width=155,Height=33};edit.Click+=(s,e)=>EditProduct();bar.Controls.Add(edit);
   var qrButton=new Button {Text="QR Code produto",Width=145,Height=33};qrButton.Click+=(s,e)=>ShowProductQr();bar.Controls.Add(qrButton);
   var clear=new Button {Text="Limpar busca",Width=110,Height=33};clear.Click+=(s,e)=>{search.Clear();currentPage=0;LoadProducts();search.Focus();};bar.Controls.Add(clear);
   var metricsButton=new Button {Text="Calcular indicadores",Width=175,Height=33};metricsButton.Click+=(s,e)=>{calculateMetrics=true;LoadProducts();};bar.Controls.Add(metricsButton);
   var refresh=new Button {Text="Atualizar",Width=95,Height=33};refresh.Click+=(s,e)=>LoadProducts();bar.Controls.Add(refresh);

   var reactivate=new Button {Text="Reativar selecionado",Width=165,Height=33};reactivate.Click+=(s,e)=>ReactivateProduct();bar.Controls.Add(reactivate);
   var import=new Button {Text="Importar CSV",Width=125,Height=33};import.Click+=(s,e)=>ImportProductsCsv();bar.Controls.Add(import);
   var export=new Button {Text="Exportar CSV",Width=125,Height=33};export.Click+=(s,e)=>ExportProducts();bar.Controls.Add(export);
   var barcodeLookup=new Button {Text="Consultar código",Width=155,Height=33};barcodeLookup.Click+=async (s,e)=>await ConsultBarcode(barcodeLookup);bar.Controls.Add(barcodeLookup);
   var compareBarcode=new Button {Text="Confrontar cadastro x internet",Width=235,Height=33};
   compareBarcode.Click+=async (sender,args)=>await CompareSelectedProductOnline(compareBarcode);
   bar.Controls.Add(compareBarcode);
   var research=new Button{Text="CENTRAL DE PESQUISA",Width=190,Height=33,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
   research.Click+=(sender,args)=>OpenBarcodeResearchCenter(null,null);
   bar.Controls.Add(research);
   var fiscalResearch=new Button{Text="PESQUISA FISCAL / NCM",Width=200,Height=33};
   fiscalResearch.Click+=(sender,args)=>OpenFiscalResearchCenter(null,null);
   bar.Controls.Add(fiscalResearch);
   var copyBarcode=new Button {Text="Copiar código",Width=140,Height=33};copyBarcode.Click+=(s,e)=>CopySelectedBarcode();bar.Controls.Add(copyBarcode);
   var details=new Button {Text="Detalhes do produto",Width=180,Height=33};details.Click+=(s,e)=>ShowSelectedProductDetails();bar.Controls.Add(details);
   var addQuantity=new Button {Name="amzgProductsAddQuantity",Text="Adicionar QTD",Width=132,Height=33};
   addQuantity.Click+=(s,e)=>AddProductQuantity();bar.Controls.Add(addQuantity);
   var correctQty=new Button{Name="amzgProductsCorrectQuantity",Text="Corrigir QTD atual",Width=150,Height=33,
    BackColor=Color.FromArgb(193,37,53),ForeColor=Color.White};
   correctQty.Click+=(sender,args)=>CorrectCurrentQuantity();bar.Controls.Add(correctQty);
   if(rapidInventoryMode){
    var correctValues=new Button{Text="CORRIGIR QTD / CUSTO / VENDA",Width=255,Height=35,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
    correctValues.Click+=(sender,args)=>CorrectQuickInventoryValues();
    bar.Controls.Add(correctValues);
   }
   var history=new Button {Text="Histórico QTD",Width=150,Height=33};history.Click+=(s,e)=>ShowProductQuantityHistory();bar.Controls.Add(history);
   var exportHistory=new Button {Text="Exportar histórico QTD",Width=190,Height=33};exportHistory.Click+=(s,e)=>ExportProductQuantityHistory();bar.Controls.Add(exportHistory);
   var resetFilters=new Button {Text="Mostrar todos",Width=145,Height=33};resetFilters.Click+=(s,e)=>{search.Clear();currentPage=0;statusFilter.SelectedIndex=0;LoadProducts();};bar.Controls.Add(resetFilters);
   previousPage.Click+=(s,e)=>{if(currentPage>0){currentPage--;LoadProducts();}};bar.Controls.Add(previousPage);
   nextPage.Click+=(s,e)=>{currentPage++;LoadProducts();};bar.Controls.Add(nextPage);
   searchDelay.Tick+=(s,e)=>{searchDelay.Stop();currentPage=0;LoadProducts();};
   search.TextChanged+=(s,e)=>{searchDelay.Stop();searchDelay.Start();};
   search.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;searchDelay.Stop();currentPage=0;LoadProducts();}};
   grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>=0&&grid.Columns[e.ColumnIndex].Name!="selecionar"){grid.CurrentCell=grid.Rows[e.RowIndex].Cells[e.ColumnIndex];if(rapidInventoryMode)ChooseQuickInventoryForSale();else EditProduct();}};
   grid.CurrentCellDirtyStateChanged+=(s,e)=>{if(grid.IsCurrentCellDirty&&grid.CurrentCell!=null&&grid.Columns[grid.CurrentCell.ColumnIndex].Name=="selecionar")grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
   grid.CellValueChanged+=(s,e)=>{if(e.RowIndex<0||e.ColumnIndex<0||grid.Columns[e.ColumnIndex].Name!="selecionar")return;long id;if(long.TryParse(Convert.ToString(grid.Rows[e.RowIndex].Cells["codigo_interno"].Value),out id)){if(Convert.ToBoolean(grid.Rows[e.RowIndex].Cells["selecionar"].Value))checkedProducts.Add(id);else checkedProducts.Remove(id);}};

   var menu=new ContextMenuStrip();
   foreach(Control control in bar.Controls){
    Button action=control as Button;
    if(action!=null && action!=previousPage && action!=nextPage && action!=addQuantity && action!=correctQty && action!=history){
     var entry=new ToolStripMenuItem(action.Text);
     entry.Click+=(s,e)=>action.PerformClick();
     menu.Items.Add(entry);
    }
   }
   var filters=new ToolStripMenuItem("Filtros");
   for(int i=0;i<statusFilter.Items.Count;i++){
    int index=i;
    var option=new ToolStripMenuItem(Convert.ToString(statusFilter.Items[i]));
    option.Click+=(s,e)=>statusFilter.SelectedIndex=index;
    filters.DropDownItems.Add(option);
   }
   menu.Items.Add(filters);
   var toggleMenu=new Button {Text="☰ Menu",Width=90,Height=31,BackColor=Color.FromArgb(193,37,53),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
   toggleMenu.Click+=(s,e)=>menu.Show(toggleMenu,0,toggleMenu.Height);
   searchBar.Controls.Add(toggleMenu);
   // Ações de estoque ficam visíveis no módulo Produtos, sem depender do menu rápido.
   bar.Controls.Remove(addQuantity);bar.Controls.Remove(correctQty);
   showList.Width=126;showList.Height=31;showList.Text="Mostrar todos";
   add.Width=145;add.Height=31;
   addQuantity.Width=132;addQuantity.Height=31;
   correctQty.Width=150;correctQty.Height=31;
   StyleButton(showList,Color.FromArgb(22,75,160));
   StyleButton(add,Color.FromArgb(193,37,53));
   StyleButton(addQuantity,Color.FromArgb(20,73,158));
   StyleButton(correctQty,Color.FromArgb(193,37,53));
   searchBar.Controls.Add(showList);searchBar.Controls.Add(add);
   searchBar.Controls.Add(addQuantity);searchBar.Controls.Add(correctQty);
   statusFilter.Width=115;statusFilter.DropDownWidth=192;
   statusFilter.Margin=new Padding(2,2,3,0);
   searchLine.Controls.Add(statusFilter,2,0);
   selectAll.Font=new Font("Segoe UI",9f,FontStyle.Bold);
   selectAll.Padding=new Padding(2,5,2,0);
   searchBar.Controls.Add(selectAll);
   selectAll.CheckedChanged+=(s,e)=>{if(!grid.Columns.Contains("selecionar")||!grid.Columns.Contains("codigo_interno"))return;foreach(DataGridViewRow row in grid.Rows){if(row.IsNewRow)continue;long id;if(long.TryParse(Convert.ToString(row.Cells["codigo_interno"].Value),out id)){if(selectAll.Checked)checkedProducts.Add(id);else checkedProducts.Remove(id);row.Cells["selecionar"].Value=selectAll.Checked;}}};
   var deleteSelected=new Button {Text="Excluir",Width=89,Height=31,BackColor=Color.FromArgb(180,35,45),ForeColor=Color.White};
   deleteSelected.Click+=(s,e)=>DeleteCheckedProducts();searchBar.Controls.Add(deleteSelected);
   previousPage.Text="◀";previousPage.Width=42;previousPage.Height=35;
   nextPage.Text="▶";nextPage.Width=42;nextPage.Height=35;
   var pager=new TableLayoutPanel{Name="amzgProductsPager",Dock=DockStyle.Bottom,
    Height=36,ColumnCount=3,RowCount=1,Padding=new Padding(7,2,7,2),
    BackColor=Color.FromArgb(231,240,252)};
   pager.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   pager.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,46));
   pager.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,46));
   pager.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   info.Dock=DockStyle.Fill;info.TextAlign=ContentAlignment.MiddleLeft;
   info.Font=new Font("Segoe UI",8.7f,FontStyle.Bold);
   pager.Controls.Add(info,0,0);
   previousPage.Dock=DockStyle.Fill;nextPage.Dock=DockStyle.Fill;
   previousPage.Margin=new Padding(1,0,1,0);
   nextPage.Margin=new Padding(1,0,1,0);
   pager.Controls.Add(previousPage,1,0);pager.Controls.Add(nextPage,2,0);
   header.Controls.Add(searchBar);header.Controls.Add(searchLine);
   metrics.BackColor=Color.FromArgb(229,242,255);metrics.ForeColor=Color.FromArgb(20,40,75);metrics.Font=new Font("Segoe UI",11,FontStyle.Bold);
   StyleProductsScreen(bar);
   if(!grid.Columns.Contains("selecionar"))grid.Columns.Add(new DataGridViewCheckBoxColumn {Name="selecionar",HeaderText="☐",Width=45,MinimumWidth=40,ReadOnly=false,Frozen=true});
   // Layout vertical unico: cabeçalho, informacoes, tabela e paginacao.
   // Remover o antigo painel branco evita encobrir um resultado encontrado.
   var productsLayout=new TableLayoutPanel{Name="amzgProductsMainLayout",
    Dock=DockStyle.Fill,ColumnCount=1,RowCount=rapidInventoryMode?5:4,
    Margin=Padding.Empty,Padding=Padding.Empty,BackColor=Color.White};
   productsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   productsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,92));
   productsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
   productsLayout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   productsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
   header.Dock=DockStyle.Fill;header.Margin=Padding.Empty;
   metrics.Dock=DockStyle.Fill;metrics.Margin=Padding.Empty;
   grid.Dock=DockStyle.Fill;grid.Margin=Padding.Empty;grid.Visible=true;
   pager.Dock=DockStyle.Fill;pager.Margin=Padding.Empty;
   productsLayout.Controls.Add(header,0,0);
   productsLayout.Controls.Add(metrics,0,1);
   productsLayout.Controls.Add(grid,0,2);
   productsLayout.Controls.Add(pager,0,3);
   if(rapidInventoryMode){
    var saleBar=new FlowLayoutPanel{Name="amzgProductsQuickSaleBar",Dock=DockStyle.Fill,
     Padding=new Padding(7,2,7,2),WrapContents=false,AutoScroll=true,
     BackColor=Color.FromArgb(218,233,250)};
    var addToSale=new Button{Text="ADICIONAR SELECIONADO A VENDA ANOTADA",
     Width=308,Height=32,BackColor=Color.FromArgb(21,75,156),ForeColor=Color.White};
    addToSale.Click+=(sender,args)=>ChooseQuickInventoryForSale();
    var correct=new Button{Text="CORRIGIR ESTOQUE / CUSTO / PREÇO",
     Width=270,Height=32,BackColor=Color.FromArgb(21,75,156),ForeColor=Color.White};
    correct.Click+=(sender,args)=>CorrectQuickInventoryValues();
    saleBar.Controls.Add(addToSale);saleBar.Controls.Add(correct);
    productsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
    productsLayout.Controls.Add(saleBar,0,4);
    Text="Lançamento rápido | Estoque completo - editar produtos";
   }
   Controls.Add(productsLayout);
   info.Text="  Bipe ou pesquise pelo codigo de barras ou nome do produto.";
   previousPage.Enabled=false;nextPage.Enabled=false;
   // Sem botão extra: a tabela abre e a pesquisa filtra na mesma janela.
   Load+=(sender,args)=>{LoadProducts();search.Focus();};
   Shown+=(sender,args)=>search.Focus();
  }
  bool resizingProductsToolbar=false;
  void ResizeProductsToolbar(FlowLayoutPanel bar){
   if(resizingProductsToolbar)return;
   resizingProductsToolbar=true;
   try{
    int available=Math.Max(300,bar.ClientSize.Width-bar.Padding.Horizontal-12);
    int rowWidth=0,rows=1,rowHeight=0;
    foreach(Control control in bar.Controls){
     if(!control.Visible)continue;
     int w=control.Width+control.Margin.Horizontal;
     int h=control.Height+control.Margin.Vertical;
     if(rowWidth>0&&rowWidth+w>available){rows++;rowWidth=0;}
     rowWidth+=w;rowHeight=Math.Max(rowHeight,h);
    }
    int desired=Math.Max(46,bar.Padding.Vertical+rows*Math.Max(34,rowHeight)+6);
    if(bar.Height!=desired)bar.Height=desired;
   }finally{resizingProductsToolbar=false;}
  }
  static void StyleButton(Button b,Color background){
   b.UseVisualStyleBackColor=false;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=1;
   b.FlatAppearance.BorderColor=Color.FromArgb(22,35,55);b.BackColor=background;
   b.ForeColor=Color.White;b.Font=new Font("Segoe UI",9,FontStyle.Bold);
   b.Padding=new Padding(4,1,4,1);b.Height=Math.Max(b.Height,32);
  }
  static void FitDialogToScreen(Form form){
   var bounds=Screen.FromControl(form).WorkingArea;
   int maxWidth=Math.Max(320,bounds.Width-24);
   int maxHeight=Math.Max(240,bounds.Height-24);
   form.MinimumSize=Size.Empty;
   if(form.Width>maxWidth)form.Width=maxWidth;
   if(form.Height>maxHeight)form.Height=maxHeight;
   form.AutoScroll=true;
   form.StartPosition=FormStartPosition.CenterParent;
  }
  static void StyleDialog(Form form,TableLayoutPanel panel){
   form.BackColor=Color.FromArgb(229,242,255);form.ForeColor=Color.FromArgb(18,31,50);
   form.Font=new Font("Segoe UI",10,FontStyle.Bold);
   form.Load+=(s,e)=>FitDialogToScreen(form);
   panel.AutoScroll=true;
   panel.BackColor=form.BackColor;
   foreach(Control control in panel.Controls){
    if(control is Label){control.ForeColor=Color.FromArgb(18,31,50);control.Font=new Font("Segoe UI",10,FontStyle.Bold);}
    if(control is TextBox || control is NumericUpDown){control.BackColor=Color.White;control.ForeColor=Color.Black;control.Font=new Font("Segoe UI",11,FontStyle.Regular);}
    if(control is Button)StyleButton((Button)control,Color.FromArgb(19,92,169));
   }
  }
  void StyleProductsScreen(FlowLayoutPanel bar){
   search.BackColor=Color.White;search.ForeColor=Color.Black;search.Font=new Font("Segoe UI",11,FontStyle.Regular);
   int index=0;foreach(Control control in bar.Controls)if(control is Button){
    bool primary=index==1||index==2;
    StyleButton((Button)control,primary?Color.FromArgb(190,30,48):Color.FromArgb(20,73,158));
    index++;
   }
   grid.BackgroundColor=Color.White;grid.DefaultCellStyle.BackColor=Color.White;grid.DefaultCellStyle.ForeColor=Color.Black;
   grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(220,95,105);grid.DefaultCellStyle.SelectionForeColor=Color.White;
   grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(220,95,105);grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
   grid.EnableHeadersVisualStyles=false;grid.Font=new Font("Segoe UI",9.3f,FontStyle.Regular);
   grid.DefaultCellStyle.Padding=new Padding(3,2,3,2);
   grid.RowTemplate.Height=30;grid.RowTemplate.MinimumHeight=30;grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(240,247,254);
   grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
   grid.RowHeadersVisible=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;
   grid.ColumnHeadersHeight=38;grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
   grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
   grid.AllowUserToResizeColumns=true;grid.AllowUserToOrderColumns=false;grid.AllowUserToResizeRows=false;
   grid.ColumnWidthChanged+=(s,e)=>{if(!applyingColumnWidths&&e.Column!=null){savedColumnWidths[e.Column.Name]=e.Column.Width;SaveColumnWidths();}};
   grid.DefaultCellStyle.WrapMode=DataGridViewTriState.False;
   grid.DataBindingComplete+=(s,e)=>{
    applyingColumnWidths=true;
    try{
    if(!grid.Columns.Contains("selecionar")){var checkbox=new DataGridViewCheckBoxColumn {Name="selecionar",HeaderText="✓",Width=45,MinimumWidth=40,ReadOnly=false};grid.Columns.Insert(0,checkbox);}
    if(!grid.Columns.Contains("codigo_interno"))return;
    foreach(DataGridViewRow row in grid.Rows){long id;if(long.TryParse(Convert.ToString(row.Cells["codigo_interno"].Value),out id))row.Cells["selecionar"].Value=checkedProducts.Contains(id);}
    foreach(DataGridViewColumn col in grid.Columns){col.ReadOnly=col.Name!="selecionar";col.Resizable=DataGridViewTriState.True;col.MinimumWidth=55;col.Width=115;col.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;string heading=col.HeaderText.Replace("_"," ");col.HeaderText=System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(heading.ToLowerInvariant());}
    if(grid.Columns.Contains("codigo_interno"))grid.Columns["codigo_interno"].Width=95;
    if(grid.Columns.Contains("codigo_barras"))grid.Columns["codigo_barras"].Width=160;
    if(grid.Columns.Contains("descricao")){var desc=grid.Columns["descricao"];desc.MinimumWidth=170;desc.Width=Math.Max(205,Math.Min(355,grid.ClientSize.Width*42/100));desc.DefaultCellStyle.WrapMode=DataGridViewTriState.False;desc.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleLeft;}
    if(grid.Columns.Contains("qtd")){grid.Columns["qtd"].HeaderText="QTD";grid.Columns["qtd"].Width=74;}
    foreach(DataGridViewColumn col in grid.Columns){int saved;if(savedColumnWidths.TryGetValue(col.Name,out saved))col.Width=Math.Max(col.MinimumWidth,saved);}
    grid.Columns["selecionar"].Width=45;grid.Columns["selecionar"].ReadOnly=false;grid.Columns["selecionar"].DisplayIndex=0;
    grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;
    }finally{applyingColumnWidths=false;}
   };
   grid.CellFormatting+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>=0&&grid.Columns[e.ColumnIndex].Name=="descricao"&&e.Value!=null){e.CellStyle.Alignment=DataGridViewContentAlignment.MiddleLeft;e.CellStyle.Padding=new Padding(5,2,5,2);}};
   info.BackColor=Color.FromArgb(229,242,255);info.ForeColor=Color.FromArgb(20,35,55);info.Font=new Font("Segoe UI",10,FontStyle.Bold);
  }
  SQLiteConnection Open(bool readOnly=true){
   var c=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=db,ReadOnly=readOnly,FailIfMissing=true}.ToString());c.Open();return c;
  }
  HashSet<string> ProductColumns(SQLiteConnection c){
   var cols=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   using(var cmd=new SQLiteCommand("PRAGMA table_info(products)",c))
   using(var r=cmd.ExecuteReader())while(r.Read())cols.Add(Convert.ToString(r["name"]));
   return cols;
  }
  bool IsWeightedProduct(long id){
   using(var c=Open()){
    var cols=ProductColumns(c);
    string weightCol=cols.Contains("sold_by_weight")?"sold_by_weight":
     cols.Contains("is_weighted")?"is_weighted":cols.Contains("por_peso")?"por_peso":null;
    if(weightCol==null)return false;
    using(var cmd=new SQLiteCommand("SELECT COALESCE(\""+weightCol+"\",0) FROM products WHERE id=@id",c)){
     cmd.Parameters.AddWithValue("@id",id);
     object value=cmd.ExecuteScalar();
     if(value==null||value==DBNull.Value)return false;
     string raw=Convert.ToString(value).Trim();
     return raw.Length>0&&raw!="0"&&!raw.Equals("false",StringComparison.OrdinalIgnoreCase);
    }
   }
  }
  string CreateStockBackup(SQLiteConnection source,string prefix){
   string databaseDirectory=System.IO.Path.GetDirectoryName(db);
   if(string.IsNullOrWhiteSpace(databaseDirectory))databaseDirectory=Environment.CurrentDirectory;
   string config=System.IO.Path.Combine(databaseDirectory,"backup-location.txt");
   string backupDir=System.IO.File.Exists(config)?
    System.IO.File.ReadAllText(config).Trim():System.IO.Path.Combine(databaseDirectory,"Backups");
   if(string.IsNullOrWhiteSpace(backupDir)||!System.IO.Path.IsPathRooted(backupDir))
    throw new Exception("Pasta de backup inválida. Estoque não alterado.");
   System.IO.Directory.CreateDirectory(backupDir);
   string backup=System.IO.Path.Combine(backupDir,prefix+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".db");
   using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
    copy.Open();
    source.BackupDatabase(copy,"main","main",-1,null,0);
    using(var check=new SQLiteCommand("PRAGMA integrity_check",copy))
     if(Convert.ToString(check.ExecuteScalar())!="ok")throw new Exception("Backup com falha de integridade. Estoque não alterado.");
   }
   if(!System.IO.File.Exists(backup)||new System.IO.FileInfo(backup).Length<=0)
    throw new Exception("Backup vazio. Estoque não alterado.");
   return backup;
  }
  void ExportProductQuantityHistory(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto para exportar o histórico.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Produto inválido.");return;}
   string description=Convert.ToString(grid.CurrentRow.Cells["descricao"].Value);
   try{
    using(var c=Open()){
     using(var exists=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='product_quantity_movements'",c)){
      if(Convert.ToInt64(exists.ExecuteScalar())==0){MessageBox.Show("Ainda não existem entradas de QTD registradas para exportação.");return;}
     }
     using(var check=new SQLiteCommand("SELECT COUNT(*) FROM product_quantity_movements WHERE product_id=@id",c)){
      check.Parameters.AddWithValue("@id",id);
      if(Convert.ToInt64(check.ExecuteScalar())==0){MessageBox.Show("Este produto não possui entradas de QTD registradas.");return;}
     }
     using(var dlg=new SaveFileDialog {Title="Exportar histórico de QTD",Filter="CSV separado por ponto e vírgula (*.csv)|*.csv",FileName="historico-qtd-produto-"+id+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"}){
      if(dlg.ShowDialog(this)!=DialogResult.OK)return;
      string temp=dlg.FileName+".tmp-"+Guid.NewGuid().ToString("N");
      try{
       using(var cmd=new SQLiteCommand("SELECT movement_at,quantity_before,quantity_added,quantity_after,reason FROM product_quantity_movements WHERE product_id=@id ORDER BY id",c))
       using(var writer=new System.IO.StreamWriter(temp,false,new System.Text.UTF8Encoding(true))){
        cmd.Parameters.AddWithValue("@id",id);
        writer.WriteLine("ProdutoID;Descricao;DataHora;QtdAnterior;QtdAdicionada;QtdFinal;Motivo");
        using(var r=cmd.ExecuteReader())while(r.Read()){
         var cells=new string[]{id.ToString(),description,Convert.ToString(r.GetValue(0)),Convert.ToString(r.GetValue(1),System.Globalization.CultureInfo.InvariantCulture),Convert.ToString(r.GetValue(2),System.Globalization.CultureInfo.InvariantCulture),Convert.ToString(r.GetValue(3),System.Globalization.CultureInfo.InvariantCulture),Convert.ToString(r.GetValue(4))};
         for(int i=0;i<cells.Length;i++)cells[i]="\""+(cells[i]??"").Replace("\"","\"\"")+"\"";
         writer.WriteLine(string.Join(";",cells));
        }
       }
       if(System.IO.File.Exists(dlg.FileName))System.IO.File.Delete(dlg.FileName);
       System.IO.File.Move(temp,dlg.FileName);
       MessageBox.Show("Histórico de QTD exportado. O estoque e o banco não foram alterados.","Exportação concluída");
      }finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}
     }
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível exportar o histórico.\n"+ex.Message,"Exportação de QTD",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  void ShowProductQuantityHistory(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto para consultar o histórico.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Produto inválido.");return;}
   string description=Convert.ToString(grid.CurrentRow.Cells["descricao"].Value);
   try{
    var history=new DataTable();
    using(var c=Open()){
     using(var exists=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='product_quantity_movements'",c)){
      if(Convert.ToInt64(exists.ExecuteScalar())==0){
       MessageBox.Show("Este produto ainda não possui histórico de entradas de QTD neste registro. Nenhum dado foi alterado.","Histórico de QTD");
       return;
      }
     }
     using(var cmd=new SQLiteCommand("SELECT movement_at AS data_hora, quantity_before AS qtd_anterior, quantity_added AS qtd_adicionada, quantity_after AS qtd_final, reason AS motivo FROM product_quantity_movements WHERE product_id=@id ORDER BY id DESC LIMIT 1000",c)){
      cmd.Parameters.AddWithValue("@id",id);
      using(var adapter=new SQLiteDataAdapter(cmd))adapter.Fill(history);
     }
    }
    using(var form=new StyledDialogForm {Text="Histórico QTD - "+description,Width=1080,Height=680,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
     var header=new Label {Dock=DockStyle.Top,Height=52,Padding=new Padding(12),Text="Produto: "+description+"  |  Entradas registradas: "+history.Rows.Count+(history.Rows.Count==1000?" (últimas 1.000)":"") ,Font=new Font("Segoe UI",10,FontStyle.Bold),BackColor=Color.FromArgb(229,242,255)};
     var table=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,DataSource=history,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect};
     var close=new Button {Text="Fechar",Dock=DockStyle.Bottom,Height=42};
     close.Click+=(s,e)=>form.Close();
     form.Controls.Add(table);form.Controls.Add(header);form.Controls.Add(close);
     form.Load+=(s,e)=>FitDialogToScreen(form);
     form.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível consultar o histórico. Nenhum dado foi alterado.\n"+ex.Message,"Histórico de QTD",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  void AddProductQuantity(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto para adicionar quantidade.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Produto inválido.");return;}
   string description=Convert.ToString(grid.CurrentRow.Cells["descricao"].Value);
   bool byWeight=IsWeightedProduct(id);
   string backupCreated=null;
   using(var form=new StyledDialogForm {Text="Adicionar QTD ao estoque",Width=650,Height=345,MinimumSize=new Size(600,320),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var panel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new Padding(15)};
    panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,175));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    var productLabel=new Label {Text=description,AutoSize=true,MaximumSize=new Size(420,75),Font=new Font("Segoe UI",11,FontStyle.Bold)};
    var quantity=new NumericUpDown {Name="amzgAddQuantityValue",DecimalPlaces=byWeight?3:0,
     Minimum=byWeight?0.001M:1M,Maximum=10000000M,Increment=byWeight?0.001M:1M,Value=1M,Width=180};
    var reason=new TextBox {Name="amzgAddQuantityReason",Text="Entrada manual de estoque",Width=230,MaxLength=250};
    panel.Controls.Add(new Label {Text="Produto",AutoSize=true},0,0);panel.Controls.Add(productLabel,1,0);
    panel.Controls.Add(new Label {Text="QTD a somar",AutoSize=true},0,1);panel.Controls.Add(quantity,1,1);
    panel.Controls.Add(new Label {Text="Motivo",AutoSize=true},0,2);panel.Controls.Add(reason,1,2);
    var save=new Button {Name="amzgAddQuantityConfirm",Text="Confirmar entrada",Width=175,Height=38};
    save.Click+=(s,e)=>{
     if(quantity.Value<=0){MessageBox.Show("Informe uma quantidade positiva.");return;}
     if(string.IsNullOrWhiteSpace(reason.Text)){MessageBox.Show("Informe o motivo da entrada.");return;}
     try{
      using(var c=Open(false)){
       decimal previous;
       using(var read=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",c)){
        read.Parameters.AddWithValue("@id",id);
        object value=read.ExecuteScalar();
        if(value==null)throw new Exception("Produto não encontrado.");
        previous=value==DBNull.Value?0:Convert.ToDecimal(value,System.Globalization.CultureInfo.InvariantCulture);
       }
       decimal next=checked(previous+quantity.Value);
       string format=byWeight?"N3":"N0";
       if(MessageBox.Show("Produto: "+description+"\nEstoque atual: "+previous.ToString(format)+"\nEntrada: +"+quantity.Value.ToString(format)+"\nNovo estoque: "+next.ToString(format)+"\n\nConfirmar?","Confirmar entrada de estoque",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
       backupCreated=CreateStockBackup(c,"antes-entrada-qtd");
       using(var tx=c.BeginTransaction()){
        using(var table=new SQLiteCommand("CREATE TABLE IF NOT EXISTS product_quantity_movements (id INTEGER PRIMARY KEY AUTOINCREMENT, product_id INTEGER NOT NULL, movement_at TEXT NOT NULL, quantity_before NUMERIC NOT NULL, quantity_added NUMERIC NOT NULL, quantity_after NUMERIC NOT NULL, reason TEXT NOT NULL)",c,tx))table.ExecuteNonQuery();
        decimal current;
        using(var read=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",c,tx)){
         read.Parameters.AddWithValue("@id",id);
         object value=read.ExecuteScalar();
         if(value==null)throw new Exception("Produto não encontrado.");
         current=value==DBNull.Value?0:Convert.ToDecimal(value,System.Globalization.CultureInfo.InvariantCulture);
        }
        if(current!=previous)throw new Exception("Estoque alterado durante a operação. Atualize a tela e tente novamente.");
        int oldAuth;string oldOperation;
        using(var q=new SQLiteCommand("SELECT authorized,operation FROM runtime_operation_context WHERE id=1",c,tx))
        using(var rd=q.ExecuteReader()){
         if(!rd.Read())throw new Exception("Proteção de estoque não encontrada.");
         oldAuth=Convert.ToInt32(rd[0]);oldOperation=Convert.ToString(rd[1]);
        }
        using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=1,operation='ENTRADA_QTD_AUDITADA' WHERE id=1",c,tx))
         if(q.ExecuteNonQuery()!=1)throw new Exception("Entrada não autorizada.");
        using(var update=new SQLiteCommand("UPDATE products SET stock=@stock WHERE id=@id",c,tx)){
         update.Parameters.AddWithValue("@stock",next);update.Parameters.AddWithValue("@id",id);
         if(update.ExecuteNonQuery()!=1)throw new Exception("Quantidade não atualizada.");
        }
        using(var log=new SQLiteCommand("INSERT INTO product_quantity_movements(product_id,movement_at,quantity_before,quantity_added,quantity_after,reason) VALUES(@id,@date,@before,@added,@after,@reason)",c,tx)){
         log.Parameters.AddWithValue("@id",id);log.Parameters.AddWithValue("@date",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
         log.Parameters.AddWithValue("@before",previous);log.Parameters.AddWithValue("@added",quantity.Value);log.Parameters.AddWithValue("@after",next);log.Parameters.AddWithValue("@reason",reason.Text.Trim());
         if(log.ExecuteNonQuery()!=1)throw new Exception("Movimentação não registrada.");
        }
        using(var q=new SQLiteCommand("INSERT INTO stock_audit_log(product_id,product_name,barcode,event_type,quantity_before,quantity_after,quantity_delta,reference_type,reason) SELECT id,name,COALESCE(barcode,''),'ENTRADA_QTD',@before,@after,@added,'ESTOQUE',@reason FROM products WHERE id=@id",c,tx)){
         q.Parameters.AddWithValue("@before",previous);q.Parameters.AddWithValue("@after",next);q.Parameters.AddWithValue("@added",quantity.Value);q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@reason",reason.Text.Trim());if(q.ExecuteNonQuery()!=1)throw new Exception("Falha na auditoria.");
        }
        using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=@auth,operation=@operation WHERE id=1",c,tx)){
         q.Parameters.AddWithValue("@auth",oldAuth);q.Parameters.AddWithValue("@operation",oldOperation);if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao restaurar proteção.");
        }
        tx.Commit();
       }
      }
      form.DialogResult=DialogResult.OK;form.Close();
     }catch(Exception ex){MessageBox.Show(ex.Message,"Entrada de QTD não salva",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    };
    panel.Controls.Add(save,1,3);StyleDialog(form,panel);form.Controls.Add(panel);
    if(form.ShowDialog(this)==DialogResult.OK){LoadProducts();info.Text="Quantidade adicionada e auditada. Backup: "+System.IO.Path.GetFileName(backupCreated??"");}
   }
  }
  void AddQuantityForProduct(long id,string description,decimal suggested){
   bool byWeight=IsWeightedProduct(id);
   decimal minimum=byWeight?0.001M:1M;
   decimal initial=byWeight?suggested:Math.Round(suggested,0,MidpointRounding.AwayFromZero);
   initial=Math.Max(minimum,initial);
   using(var form=new StyledDialogForm {Text="Registrar QTD do produto",Width=460,Height=250,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog}){
    var label=new Label {Text=description,Left=15,Top=15,Width=410,Height=45};
    var quantity=new NumericUpDown {Name="amzgRegisterQuantityValue",Left=15,Top=72,Width=180,DecimalPlaces=byWeight?3:0,
     Increment=byWeight?0.001M:1M,Maximum=10000000,Minimum=minimum,Value=initial};
    var save=new Button {Text="Confirmar entrada de QTD",Left=15,Top=125,Width=225,Height=36};
    form.Controls.AddRange(new Control[]{label,quantity,save});
    save.Click+=(s,e)=>{
     try{
      using(var conn=Open(false)){
       string backup=CreateStockBackup(conn,"antes-entrada-qtd");
       using(var tx=conn.BeginTransaction()){
        decimal before;
        using(var q=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",conn,tx)){q.Parameters.AddWithValue("@id",id);object val=q.ExecuteScalar();if(val==null)throw new Exception("Produto não encontrado.");before=Convert.ToDecimal(val==DBNull.Value?0:val);}
        decimal after=checked(before+quantity.Value);
        using(var q=new SQLiteCommand("CREATE TABLE IF NOT EXISTS product_quantity_movements (id INTEGER PRIMARY KEY AUTOINCREMENT,product_id INTEGER NOT NULL,movement_at TEXT NOT NULL,quantity_before NUMERIC NOT NULL,quantity_added NUMERIC NOT NULL,quantity_after NUMERIC NOT NULL,reason TEXT NOT NULL)",conn,tx))q.ExecuteNonQuery();
        // Autoriza esta entrada somente durante a transação e restaura a proteção em seguida.
        int oldAuth;string oldOperation;
        using(var q=new SQLiteCommand("SELECT authorized,operation FROM runtime_operation_context WHERE id=1",conn,tx))
        using(var rd=q.ExecuteReader()){
         if(!rd.Read())throw new Exception("Proteção de estoque não encontrada.");
         oldAuth=Convert.ToInt32(rd[0]);oldOperation=Convert.ToString(rd[1]);
        }
        using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=1,operation='ENTRADA_QTD_AUDITADA' WHERE id=1",conn,tx))
         if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao autorizar entrada de estoque.");
        using(var q=new SQLiteCommand("UPDATE products SET stock=@stock WHERE id=@id",conn,tx)){q.Parameters.AddWithValue("@stock",after);q.Parameters.AddWithValue("@id",id);if(q.ExecuteNonQuery()!=1)throw new Exception("Estoque não atualizado.");}
        using(var q=new SQLiteCommand("INSERT INTO product_quantity_movements(product_id,movement_at,quantity_before,quantity_added,quantity_after,reason) VALUES(@id,@time,@before,@added,@after,@reason)",conn,tx)){
         q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@time",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));q.Parameters.AddWithValue("@before",before);q.Parameters.AddWithValue("@added",quantity.Value);q.Parameters.AddWithValue("@after",after);q.Parameters.AddWithValue("@reason","Entrada de QTD pelo cadastro de produto");q.ExecuteNonQuery();
        }
        using(var audit=new SQLiteCommand("INSERT INTO stock_audit_log(product_id,product_name,barcode,event_type,quantity_before,quantity_after,quantity_delta,reference_type,reason) SELECT id,name,COALESCE(barcode,''),'ENTRADA_QTD',@before,@after,@added,'ESTOQUE','Entrada de QTD pelo cadastro' FROM products WHERE id=@id",conn,tx)){
         audit.Parameters.AddWithValue("@before",before);audit.Parameters.AddWithValue("@after",after);audit.Parameters.AddWithValue("@added",quantity.Value);audit.Parameters.AddWithValue("@id",id);
         if(audit.ExecuteNonQuery()!=1)throw new Exception("Falha na auditoria.");
        }
        using(var restore=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=@auth,operation=@operation WHERE id=1",conn,tx)){
         restore.Parameters.AddWithValue("@auth",oldAuth);restore.Parameters.AddWithValue("@operation",oldOperation);if(restore.ExecuteNonQuery()!=1)throw new Exception("Falha ao restaurar proteção.");
        }
        tx.Commit();
       }
      }
      form.DialogResult=DialogResult.OK;form.Close();
     }catch(Exception ex){MessageBox.Show(ex.Message,"Entrada de QTD não realizada");}
    };
    if(form.ShowDialog(this)==DialogResult.OK)LoadProducts();
   }
  }
  // Etiqueta gerada em memória, sem modificar cadastro ou estoque.
  void ShowProductQr(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione o produto para ver seu QR Code.");return;}
   long id;if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Selecione um produto válido.");return;}
   try{
    string name;
    using(var c=Open(true))
    using(var cmd=new SQLiteCommand("SELECT name FROM products WHERE id=@id",c)){
     cmd.Parameters.AddWithValue("@id",id);
     object value=cmd.ExecuteScalar();
     if(value==null)throw new Exception("Produto não encontrado.");
     name=Convert.ToString(value);
    }
    string payload="AMZG-PRODUTO:"+id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    using(var gen=new QRCodeGenerator())
    using(var data=gen.CreateQrCode(payload,QRCodeGenerator.ECCLevel.Q))
    using(var qr=new QRCode(data))
    using(var graphic=qr.GetGraphic(9))
    using(var form=new StyledDialogForm{Text="Etiqueta QR Code - "+name,Width=540,Height=580,StartPosition=FormStartPosition.CenterParent,BackColor=Color.FromArgb(229,242,255)}){
     var title=new Label{Text=name,TextAlign=ContentAlignment.MiddleCenter,Dock=DockStyle.Top,Height=64,Font=new Font("Segoe UI",13,FontStyle.Bold)};
     var idLabel=new Label{Text="Identificador permanente: "+id+" (não muda na ordem alfabética)",TextAlign=ContentAlignment.MiddleCenter,Dock=DockStyle.Top,Height=39};
     var picture=new PictureBox{Image=(Bitmap)graphic.Clone(),Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.White};
     var toolbar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=63,Padding=new Padding(7)};
     var print=new Button{Text="Imprimir etiqueta",Width=180,Height=39};
     print.Click+=(s,e)=>{
      try{
       using(var document=new PrintDocument()){
        document.DocumentName="Armazém Gratidão - QR "+name;
        document.PrintPage+=(sender,args)=>{
         var bounds=args.MarginBounds;
         using(var heading=new Font("Arial",12,FontStyle.Bold)){
          var textBounds=new RectangleF(bounds.Left,bounds.Top,bounds.Width,52);
          args.Graphics.DrawString(name,heading,Brushes.Black,textBounds);
         }
         int sz=Math.Min(bounds.Width,330),left=bounds.Left+(bounds.Width-sz)/2;
         args.Graphics.DrawImage(graphic,new Rectangle(left,bounds.Top+66,sz,sz));
         using(var font=new Font("Arial",10))args.Graphics.DrawString("Código interno: "+id,font,Brushes.Black,bounds.Left,bounds.Top+sz+76);
         args.HasMorePages=false;
        };
        using(var dlg=new PrintDialog{Document=document,UseEXDialog=true})if(dlg.ShowDialog(form)==DialogResult.OK)document.Print();
       }
      }catch(Exception ex){MessageBox.Show("Falha ao imprimir: "+ex.Message,"QR Code");}
     };
     var close=new Button{Text="Fechar",Width=100,Height=39};close.Click+=(s,e)=>form.Close();
     toolbar.Controls.Add(print);toolbar.Controls.Add(close);
     form.Controls.Add(picture);form.Controls.Add(idLabel);form.Controls.Add(title);form.Controls.Add(toolbar);
     form.ShowDialog(this);picture.Image.Dispose();picture.Image=null;
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível gerar a etiqueta QR: "+ex.Message,"Produtos",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  void ReactivateProduct(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto inativo.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Produto inválido.");return;}
   try{
    using(var c=Open(false)){
     var cols=ProductColumns(c);
     string column=cols.Contains("active")?"active":cols.Contains("is_active")?"is_active":cols.Contains("ativo")?"ativo":null;
     if(column==null){MessageBox.Show("Este banco não possui campo de situação compatível. Nada foi alterado.");return;}
     using(var check=new SQLiteCommand("SELECT COALESCE(\""+column+"\",1) FROM products WHERE id=@id",c)){
      check.Parameters.AddWithValue("@id",id);
      object value=check.ExecuteScalar();
      if(value==null){MessageBox.Show("Produto não encontrado.");return;}
      if(Convert.ToInt32(value)!=0){MessageBox.Show("Este produto já está ativo.");return;}
     }
     if(MessageBox.Show("Reativar o produto selecionado? O estoque não será alterado.","Confirmar reativação",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
     string backup=db+".antes-reativar-produto-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
     using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=backup}.ToString())){
      copy.Open();c.BackupDatabase(copy,"main","main",-1,null,0);
     }
     using(var tx=c.BeginTransaction())using(var cmd=new SQLiteCommand("UPDATE products SET \""+column+"\"=1 WHERE id=@id AND COALESCE(\""+column+"\",1)=0",c,tx)){
      cmd.Parameters.AddWithValue("@id",id);
      if(cmd.ExecuteNonQuery()!=1)throw new Exception("Nenhum produto foi reativado.");
      tx.Commit();
     }
    }
    LoadProducts();MessageBox.Show("Produto reativado. Estoque preservado.");
   }catch(Exception ex){MessageBox.Show(ex.Message,"Falha na reativação");}
  }
  void ImportProductsCsv(){
   using(var dlg=new OpenFileDialog {Title="Importar produtos (CSV)",Filter="CSV (*.csv)|*.csv"}){
    if(dlg.ShowDialog(this)!=DialogResult.OK)return;
    try{
     var rows=new List<string[]>();
     var lines=System.IO.File.ReadAllLines(dlg.FileName,System.Text.Encoding.UTF8);
     if(lines.Length<2)throw new Exception("Arquivo sem produtos.");
     var header=ParseCsvLine(lines[0]);
     int barcodeIndex=-1,nameIndex=-1,priceIndex=-1,costIndex=-1,stockIndex=-1,brandIndex=-1,categoryIndex=-1;
     for(int i=0;i<header.Count;i++){
      string h=header[i].Trim().Trim('\uFEFF').ToLowerInvariant().Replace(" ","").Replace("_","");
      if(h=="codigodebarras"||h=="barcode"||h=="ean")barcodeIndex=i;
      if(h=="descricao"||h=="name"||h=="produto")nameIndex=i;
      if(h=="preco"||h=="price"||h=="precovenda")priceIndex=i;
      if(h=="custo"||h=="cost")costIndex=i;
      if(h=="estoque"||h=="stock")stockIndex=i;
      if(h=="marca"||h=="brand")brandIndex=i;
      if(h=="categoria"||h=="category")categoryIndex=i;
     }
     if(barcodeIndex<0||nameIndex<0||priceIndex<0)throw new Exception("CSV precisa ter CodigoDeBarras, Descricao e Preco.");
     var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
     for(int n=1;n<lines.Length;n++){
      if(string.IsNullOrWhiteSpace(lines[n]))continue;
      var fields=ParseCsvLine(lines[n]);
      int max=Math.Max(barcodeIndex,Math.Max(nameIndex,priceIndex));
      if(fields.Count<=max)throw new Exception("Linha "+(n+1)+": colunas insuficientes.");
      string code=fields[barcodeIndex].Trim(),name=fields[nameIndex].Trim();
      if(code.Length==0||name.Length==0)throw new Exception("Linha "+(n+1)+": código ou descrição vazios.");
      if(!seen.Add(code))throw new Exception("Código duplicado no CSV: "+code);
      decimal price=ParseMoney(fields[priceIndex],n+1);
      decimal cost=costIndex>=0&&costIndex<fields.Count?ParseMoney(fields[costIndex],n+1):0;
      decimal stock=stockIndex>=0&&stockIndex<fields.Count?ParseMoney(fields[stockIndex],n+1):0;
      if(price<0||cost<0||stock<0)throw new Exception("Linha "+(n+1)+": valores negativos.");
      string brand=brandIndex>=0&&brandIndex<fields.Count?fields[brandIndex].Trim():"";
      string category=categoryIndex>=0&&categoryIndex<fields.Count?fields[categoryIndex].Trim():"";
      rows.Add(new[]{code,name,price.ToString(System.Globalization.CultureInfo.InvariantCulture),cost.ToString(System.Globalization.CultureInfo.InvariantCulture),stock.ToString(System.Globalization.CultureInfo.InvariantCulture),brand,category});
     }
     if(rows.Count==0)throw new Exception("Nenhum produto válido.");
     using(var c=Open(false)){
      var cols=ProductColumns(c);
      foreach(var required in new[]{"barcode","name","price","cost","stock"})if(!cols.Contains(required))throw new Exception("Banco incompatível: falta products."+required);
      if((brandIndex>=0&&!cols.Contains("brand"))||(categoryIndex>=0&&!cols.Contains("category")))
       throw new Exception("O arquivo possui Marca ou Categoria, mas o banco não contém esses campos. Importação cancelada para evitar perda de dados.");
      int existing=0;
      using(var check=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE barcode=@barcode",c)){
       var p=check.Parameters.Add("@barcode",DbType.String);
       foreach(var row in rows){p.Value=row[0];if(Convert.ToInt64(check.ExecuteScalar())>0)existing++;}
      }
      if(MessageBox.Show("Produtos no arquivo: "+rows.Count+"\nJá cadastrados (serão ignorados): "+existing+"\nNovos: "+(rows.Count-existing)+"\n\nNenhum cadastro ou estoque existente será modificado. Importar?","Conferir importação",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
      if(existing==rows.Count){MessageBox.Show("Todos os produtos já estão cadastrados. Nada foi alterado.");return;}
      string backup=db+".antes-importar-produtos-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
      using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=backup}.ToString())){
       copy.Open();c.BackupDatabase(copy,"main","main",-1,null,0);
      }
      int inserted=0;
      using(var tx=c.BeginTransaction()){
       using(var check=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE barcode=@barcode",c,tx))
       using(var insert=new SQLiteCommand("INSERT INTO products(barcode,name,price,cost,stock"+(brandIndex>=0?",brand":"")+(categoryIndex>=0?",category":"")+") VALUES(@barcode,@name,@price,@cost,@stock"+(brandIndex>=0?",@brand":"")+(categoryIndex>=0?",@category":"")+")",c,tx)){
        var cp=check.Parameters.Add("@barcode",DbType.String);
        var bp=insert.Parameters.Add("@barcode",DbType.String);
        var np=insert.Parameters.Add("@name",DbType.String);
        var pp=insert.Parameters.Add("@price",DbType.Decimal);
        var co=insert.Parameters.Add("@cost",DbType.Decimal);
        var st=insert.Parameters.Add("@stock",DbType.Decimal);
        SQLiteParameter br=brandIndex>=0?insert.Parameters.Add("@brand",DbType.String):null;
        SQLiteParameter ca=categoryIndex>=0?insert.Parameters.Add("@category",DbType.String):null;
        foreach(var row in rows){
         cp.Value=row[0];if(Convert.ToInt64(check.ExecuteScalar())>0)continue;
         bp.Value=row[0];np.Value=row[1];
         pp.Value=decimal.Parse(row[2],System.Globalization.CultureInfo.InvariantCulture);
         co.Value=decimal.Parse(row[3],System.Globalization.CultureInfo.InvariantCulture);
         st.Value=decimal.Parse(row[4],System.Globalization.CultureInfo.InvariantCulture);
         if(br!=null)br.Value=row[5];
         if(ca!=null)ca.Value=row[6];
         inserted+=insert.ExecuteNonQuery();
        }
       }
       tx.Commit();
      }
      LoadProducts();MessageBox.Show(inserted+" produtos novos importados. Existentes preservados.\nBackup: "+backup);
     }
    }catch(Exception ex){MessageBox.Show(ex.Message,"Importação cancelada",MessageBoxButtons.OK,MessageBoxIcon.Error);}
   }
  }
  static decimal ParseMoney(string raw,int line){
   decimal result;
   if(!decimal.TryParse(raw.Trim(),System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.GetCultureInfo("pt-BR"),out result)
    &&!decimal.TryParse(raw.Trim(),System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out result))
    throw new Exception("Linha "+line+": número inválido: "+raw);
   return result;
  }
  static List<string> ParseCsvLine(string line){
   var values=new List<string>();var cell=new System.Text.StringBuilder();bool quoted=false;
   for(int i=0;i<line.Length;i++){
    char ch=line[i];
    if(ch=='"'){if(quoted&&i+1<line.Length&&line[i+1]=='"'){cell.Append('"');i++;}else quoted=!quoted;}
    else if(ch==';'&&!quoted){values.Add(cell.ToString());cell.Clear();}
    else cell.Append(ch);
   }
   if(quoted)throw new Exception("CSV com aspas não fechadas.");
   values.Add(cell.ToString());return values;
  }
  static string BuildProductsExportSql(HashSet<string> cols){
   string expiry=cols.Contains("expiry_date")?"expiry_date":cols.Contains("expiration_date")?"expiration_date":cols.Contains("validade")?"validade":null;
   string weight=cols.Contains("sold_by_weight")?"sold_by_weight":cols.Contains("is_weighted")?"is_weighted":cols.Contains("por_peso")?"por_peso":null;
   return "SELECT id,barcode,name,price,cost,stock"+(cols.Contains("brand")?",brand":"")+(cols.Contains("category")?",category":"")+(expiry!=null?",\""+expiry+"\"":"")+(weight!=null?",\""+weight+"\"":"")+" FROM products ORDER BY name";
  }
  void ExportProducts(){
   using(var dlg=new SaveFileDialog {Title="Exportar produtos para CSV",Filter="CSV separado por ponto e virgula (*.csv)|*.csv",FileName="produtos-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"}){
    if(dlg.ShowDialog(this)!=DialogResult.OK)return;
    try{
     using(var c=Open()){
      var cols=ProductColumns(c);
      var names=new List<string> {"ID","CodigoDeBarras","Descricao","Preco","Custo","Estoque"};
      if(cols.Contains("brand"))names.Add("Marca");
      if(cols.Contains("category"))names.Add("Categoria");
      if(cols.Contains("expiry_date")||cols.Contains("expiration_date")||cols.Contains("validade"))names.Add("Validade");
      if(cols.Contains("sold_by_weight")||cols.Contains("is_weighted")||cols.Contains("por_peso"))names.Add("VendaPorPeso");
      using(var cmd=new SQLiteCommand(BuildProductsExportSql(cols),c))
      using(var r=cmd.ExecuteReader())
      using(var writer=new System.IO.StreamWriter(dlg.FileName,false,new System.Text.UTF8Encoding(true))){
       writer.WriteLine(string.Join(";",names));
      while(r.Read()){
       var cells=new string[r.FieldCount];
       for(int i=0;i<r.FieldCount;i++)cells[i]="\""+Convert.ToString(r.GetValue(i)).Replace("\"","\"\"")+"\"";
       writer.WriteLine(string.Join(";",cells));
      }
     }
     }
     MessageBox.Show("Produtos exportados. O banco não foi modificado.");
    }catch(Exception ex){MessageBox.Show(ex.Message,"Falha na exportação");}
   }
  }
  void DeleteCheckedProducts(){
   // A linha destacada também conta como seleção, sem exigir marcar a caixa.
   var ids=new HashSet<long>(checkedProducts);
   if(ids.Count==0&&grid.CurrentRow!=null&&grid.Columns.Contains("codigo_interno")){
    long selectedId;
    if(long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out selectedId))ids.Add(selectedId);
   }
   if(ids.Count==0){MessageBox.Show("Selecione o produto que deseja excluir.");return;}
   if(MessageBox.Show("Remover "+ids.Count+" produto(s) da lista de produtos? O histórico de vendas será preservado.","Confirmar exclusão",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   try{
    using(var connection=Open(false)){
     var cols=ProductColumns(connection);
     string active=cols.Contains("active")?"active":cols.Contains("is_active")?"is_active":cols.Contains("ativo")?"ativo":null;
     // Um backup é obrigatório antes de qualquer alteração.
     string backup=db+".antes-excluir-produtos-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
     using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=backup}.ToString())){copy.Open();connection.BackupDatabase(copy,"main","main",-1,null,0);}
     using(var schema=new SQLiteCommand("ALTER TABLE products ADD COLUMN deleted INTEGER NOT NULL DEFAULT 0",connection))try{schema.ExecuteNonQuery();}catch(SQLiteException ex){if(!ex.Message.Contains("duplicate column name"))throw;}
     int removed=0;
     using(var tx=connection.BeginTransaction()){
      if(active==null){
       using(var alter=new SQLiteCommand("ALTER TABLE products ADD COLUMN active INTEGER NOT NULL DEFAULT 1",connection,tx))alter.ExecuteNonQuery();
       active="active";
      }
      foreach(long id in ids){
       using(var cmd=new SQLiteCommand("UPDATE products SET deleted=1 WHERE id=@id AND COALESCE(deleted,0)=0",connection,tx)){
        cmd.Parameters.AddWithValue("@id",id);removed+=cmd.ExecuteNonQuery();
       }
      }
      tx.Commit();
     }
     checkedProducts.Clear();
     if(selectAll.Checked)selectAll.Checked=false;
     currentPage=0;
     LoadProducts();
     MessageBox.Show(removed+" produto(s) removido(s) da lista. Histórico de vendas preservado.","Produtos");
    }
   }catch(Exception ex){MessageBox.Show("Exclusão não concluída: "+ex.Message,"Produtos",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  // Numeração de apresentação: IDs do SQLite permanecem imutáveis para preservar vendas e estoque.
  Dictionary<long,int> ProductAlphabeticalNumbers(SQLiteConnection connection,string activeColumn){
   var numbers=new Dictionary<long,int>();
   string condition=activeColumn==null?"":" WHERE COALESCE(\""+activeColumn+"\",1)<>0";
   using(var cmd=new SQLiteCommand("SELECT id FROM products"+condition+" ORDER BY name COLLATE NOCASE,id",connection))
   using(var reader=cmd.ExecuteReader()){
    int number=0;
    while(reader.Read())numbers[reader.GetInt64(0)]=++number;
   }
   return numbers;
  }
  static string SearchFoldSql(string column){
   return "AMZG_FOLD("+column+")";
  }
  internal static string SearchFold(string term){
   string normalized=(term??"").ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
   var result=new System.Text.StringBuilder();
   foreach(char c in normalized)if(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.NonSpacingMark)result.Append(c);
   return result.ToString().Normalize(System.Text.NormalizationForm.FormC);
  }
  void LoadProducts(){
   // O resultado da consulta e sempre exibido na mesma tabela.
   try{
    using(var c=Open()){
    var cols=ProductColumns(c);
    if(!cols.Contains("deleted")){
     using(var schema=Open(false))
     using(var alter=new SQLiteCommand("ALTER TABLE products ADD COLUMN deleted INTEGER NOT NULL DEFAULT 0",schema))alter.ExecuteNonQuery();
    }
    string activeColumn=cols.Contains("active")?"active":cols.Contains("is_active")?"is_active":cols.Contains("ativo")?"ativo":null;
    if(showInactive && activeColumn==null){showInactive=false;MessageBox.Show("Este banco não possui campo de situação ativo/inativo. Nenhum produto foi alterado.");}
    string filter=" AND COALESCE(deleted,0)=0";
    int mode=statusFilter.SelectedIndex;
    if(activeColumn!=null&&mode!=2)filter+=" AND COALESCE(\""+activeColumn+"\",1)=1";
    if(activeColumn!=null&&mode==2)filter+=" AND COALESCE(\""+activeColumn+"\",1)=0";
    if(mode==3)filter+=" AND COALESCE(stock,0)<=0";
    if(mode==5)filter+=" AND COALESCE(stock,0)>0 AND COALESCE(stock,0)<=5";
    if((mode==1||mode==2)&&activeColumn==null){info.Text="  Este banco não possui campo de status; filtro indisponível.";return;}
    string searchColumns=string.IsNullOrWhiteSpace(search.Text)?"1=1":SearchFoldSql("name")+" LIKE @q OR TRIM(COALESCE(barcode,'')) LIKE @q";
    if(!string.IsNullOrWhiteSpace(search.Text)&&cols.Contains("internal_code"))searchColumns+=" OR TRIM(COALESCE(internal_code,'')) LIKE @q";
    if(!string.IsNullOrWhiteSpace(search.Text)&&cols.Contains("brand"))searchColumns+=" OR "+SearchFoldSql("brand")+" LIKE @q";
    if(!string.IsNullOrWhiteSpace(search.Text)&&cols.Contains("category"))searchColumns+=" OR "+SearchFoldSql("category")+" LIKE @q";
    string extraSelect=(cols.Contains("brand")?",brand AS marca":"")+(cols.Contains("category")?",category AS categoria":"");
    string expiryColumn=cols.Contains("expiry_date")?"expiry_date":cols.Contains("expiration_date")?"expiration_date":cols.Contains("validade")?"validade":null;
    if((mode==5||mode==6)&&expiryColumn==null){info.Text="  Este banco não possui campo de validade; filtro indisponível.";grid.DataSource=null;metrics.Text="";return;}
    if(mode==4)filter+=" AND date(\""+expiryColumn+"\") < date('now','localtime') AND date(\""+expiryColumn+"\") IS NOT NULL";
    if(mode==6)filter+=" AND date(\""+expiryColumn+"\") >= date('now','localtime') AND date(\""+expiryColumn+"\") <= date('now','localtime','+30 days')";
    if(expiryColumn!=null)extraSelect+=",\""+expiryColumn+"\" AS validade";
    string weightColumn=cols.Contains("sold_by_weight")?"sold_by_weight":cols.Contains("is_weighted")?"is_weighted":cols.Contains("por_peso")?"por_peso":null;
    extraSelect+=",COALESCE(stock,0) AS qtd";
    if(weightColumn!=null)extraSelect+=",\""+weightColumn+"\" AS venda_por_peso";
    long total;
    using(var count=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE ("+searchColumns+")"+filter,c)){
     count.Parameters.AddWithValue("@q","%"+SearchFold(search.Text.Trim())+"%");
     total=Convert.ToInt64(count.ExecuteScalar());
    }
    int pages=rapidInventoryMode?1:(int)Math.Max(1,(total+PageSize-1)/PageSize);
    if(currentPage>=pages)currentPage=pages-1;
    previousPage.Enabled=currentPage>0;
    nextPage.Enabled=currentPage<pages-1;
    using(var cmd=new SQLiteCommand("SELECT id AS codigo_interno,barcode AS codigo_barras,name AS descricao"+extraSelect+",price AS preco,cost AS custo,ROUND(COALESCE(price,0)-COALESCE(cost,0),2) AS lucro_unitario,CASE WHEN COALESCE(cost,0)>0 THEN ROUND(((COALESCE(price,0)-cost)/cost)*100,2) ELSE NULL END AS margem_percentual,stock AS estoque FROM products WHERE ("+searchColumns+")"+filter+" ORDER BY name COLLATE NOCASE,id LIMIT @limit OFFSET @offset",c)){
     cmd.Parameters.AddWithValue("@q","%"+SearchFold(search.Text.Trim())+"%");
     cmd.Parameters.AddWithValue("@limit",rapidInventoryMode?Math.Max(1,total):PageSize);
     cmd.Parameters.AddWithValue("@offset",rapidInventoryMode?0:currentPage*PageSize);
     var dt=new DataTable();using(var a=new SQLiteDataAdapter(cmd))a.Fill(dt);
     // Código alfabético global: mantém o mesmo número mesmo durante pesquisas ou paginação.
     var order=ProductAlphabeticalNumbers(c,activeColumn);
     dt.Columns.Add("Código",typeof(int)).SetOrdinal(0);
     foreach(DataRow row in dt.Rows){
      long productId=Convert.ToInt64(row["codigo_interno"]);
      int displayCode;if(order.TryGetValue(productId,out displayCode))row["Código"]=displayCode;
      else row["Código"]=DBNull.Value; // Produtos inativos mantêm o ID histórico, sem interferir na sequência ativa.
     }
     grid.DataSource=dt;
     if(grid.Columns.Contains("codigo_interno"))grid.Columns["codigo_interno"].Visible=false;
     // Ordem visual igual ao cadastro; as demais colunas continuam disponíveis.
     string[] first={"descricao","qtd","preco","custo","codigo_barras"};
     // Ao recriar as colunas, a grade pode manter congelamento de uma disposição anterior.
     // Descongelar antes de alterar DisplayIndex evita InvalidOperationException no WinForms.
     foreach(DataGridViewColumn column in grid.Columns)if(column.Frozen)column.Frozen=false;
     for(int i=0;i<first.Length;i++)if(grid.Columns.Contains(first[i]))grid.Columns[first[i]].DisplayIndex=i;
     if(grid.Columns.Contains("codigo_barras"))grid.Columns["codigo_barras"].HeaderText="Código de barras";
     if(grid.Columns.Contains("descricao"))grid.Columns["descricao"].HeaderText="Descrição do produto";
     if(grid.Columns.Contains("qtd"))grid.Columns["qtd"].HeaderText="Quantidade";
     if(grid.Columns.Contains("custo")){grid.Columns["custo"].HeaderText="Custo (R$)";grid.Columns["custo"].DefaultCellStyle.Format="N2";}
     if(grid.Columns.Contains("preco")){grid.Columns["preco"].HeaderText="Preço de venda (R$)";grid.Columns["preco"].DefaultCellStyle.Format="N2";}
     if(grid.Columns.Contains("Código")){grid.Columns["Código"].HeaderText="Código interno";grid.Columns["Código"].Width=90;}
     info.Text=rapidInventoryMode?"  Estoque completo: "+dt.Rows.Count+" produtos | Duplo clique para ajustar quantidade, custo ou preço.":"  Página "+(currentPage+1)+" de "+pages+" | "+dt.Rows.Count+" exibidos nesta página | "+total+" produtos encontrados. Cadastro preservado.";
     // Indicadores completos somente sob demanda, evitando uma varredura extra a cada pesquisa.
     if(calculateMetrics)using(var totals=new SQLiteCommand("SELECT SUM(CASE WHEN COALESCE(stock,0)<=0 THEN 1 ELSE 0 END), COALESCE(SUM(COALESCE(stock,0)),0), COALESCE(SUM(COALESCE(stock,0)*COALESCE(cost,0)),0) FROM products WHERE ("+searchColumns+")"+filter,c)){
      totals.Parameters.AddWithValue("@q","%"+SearchFold(search.Text.Trim())+"%");
      using(var result=totals.ExecuteReader()){
       if(result.Read()){
        long zeroStock=result.IsDBNull(0)?0:Convert.ToInt64(result.GetValue(0));
        decimal stockTotal=result.IsDBNull(1)?0:Convert.ToDecimal(result.GetValue(1),System.Globalization.CultureInfo.InvariantCulture);
        decimal stockValue=result.IsDBNull(2)?0:Convert.ToDecimal(result.GetValue(2),System.Globalization.CultureInfo.InvariantCulture);
        metrics.Text="    PRODUTOS: "+total+"     |     SEM ESTOQUE: "+zeroStock+"     |     UNIDADES: "+stockTotal.ToString("N3")+"     |     CUSTO ESTIMADO: R$ "+stockValue.ToString("N2");
       }
      }
     }
     else metrics.Text="    Indicadores detalhados disponíveis em Calcular indicadores.";
     calculateMetrics=false;
    }
   }}catch(Exception ex){
    info.Text="  Falha ao consultar. Os produtos permanecem preservados.";
    MessageBox.Show("Não foi possível listar produtos. Nenhum dado foi alterado.\n"+ex.Message,
     "Consulta de produtos",MessageBoxButtons.OK,MessageBoxIcon.Error);
   }
  }
  // Simulador independente: só aplica o preço quando o operador clicar.
  static Control ProfitCalculator(NumericUpDown cost,NumericUpDown price,NumericUpDown quantity){
   var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,AutoScroll=true};
   var desired=new NumericUpDown{DecimalPlaces=2,Minimum=0,Maximum=10000,Width=90,Increment=1};
   var preview=new Label{AutoSize=true,Font=new Font("Segoe UI",9,FontStyle.Bold),Padding=new Padding(5,8,0,0),ForeColor=Color.FromArgb(22,75,160)};
   var apply=new Button{Text="Aplicar preço sugerido",AutoSize=true,Height=32};
   Action update=()=>{
    decimal actual=price.Value-cost.Value;
    decimal actualPercent=cost.Value>0?actual/cost.Value*100m:0m;
    decimal suggested=Math.Round(cost.Value*(1m+desired.Value/100m),2,MidpointRounding.AwayFromZero);
    preview.Text="Lucro atual R$ "+actual.ToString("N2")+" ("+actualPercent.ToString("N2")+"% sobre custo) | Margem sobre venda "+(price.Value>0?(actual/price.Value*100m).ToString("N2"):"0,00")+"% | Lucro estoque R$ "+(actual*quantity.Value).ToString("N2")+" | Preço desejado R$ "+suggested.ToString("N2");
   };
   desired.ValueChanged+=(sender,args)=>update();
   cost.ValueChanged+=(sender,args)=>update();
   price.ValueChanged+=(sender,args)=>update();
   quantity.ValueChanged+=(sender,args)=>update();
   apply.Click+=(sender,args)=>{
    decimal suggested=Math.Round(cost.Value*(1m+desired.Value/100m),2,MidpointRounding.AwayFromZero);
    if(suggested>price.Maximum){MessageBox.Show("Preço sugerido acima do limite.");return;}
    price.Value=suggested;
   };
   panel.Controls.Add(new Label{Text="Acréscimo desejado %",AutoSize=true,Padding=new Padding(0,9,0,0)});
   panel.Controls.Add(desired);panel.Controls.Add(apply);panel.Controls.Add(preview);
   update();return panel;
  }
  // O cadastro permanece aberto para edicoes; a selecao fecha o dialogo e retorna
  // somente o ID real do produto, evitando ambiguidade com codigos duplicados.
  void ChooseQuickInventoryForSale(){
   if(!rapidInventoryMode)return;
   if(grid.CurrentRow==null||!grid.Columns.Contains("codigo_interno")){
    MessageBox.Show("Selecione um produto na lista para adicionar a venda anotada.");return;
   }
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)||id<=0){
    MessageBox.Show("Produto selecionado invalido.");return;
   }
   SelectedQuickSaleProductId=id;
   DialogResult=DialogResult.OK;
   Close();
  }

  // Opcao clara para corrigir o cadastro sem confundir com editar apenas esta venda.
  // Reutiliza as rotinas existentes, inclusive backup e auditoria da quantidade real.
  void CorrectQuickInventoryValues(){
   if(!rapidInventoryMode)return;
   if(grid.CurrentRow==null){MessageBox.Show("Selecione o produto antes de corrigir.");return;}
   using(var dlg=new StyledDialogForm{Text="Corrigir dados do produto",Width=530,Height=250,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(229,242,255)}){
    var message=new Label{Text="Escolha o que deseja corrigir no cadastro:",Left=17,Top=18,Width=460,Height=34,Font=new Font("Segoe UI",11,FontStyle.Bold)};
    var quantity=new Button{Text="Quantidade REAL do estoque",Left=17,Top=73,Width=235,Height=43,BackColor=Color.FromArgb(21,75,156),ForeColor=Color.White};
    var price=new Button{Text="Custo e preco de venda",Left=263,Top=73,Width=235,Height=43,BackColor=Color.FromArgb(21,75,156),ForeColor=Color.White};
    var cancel=new Button{Text="Voltar",Left=332,Top=139,Width=166,Height=34,DialogResult=DialogResult.Cancel};
    quantity.Click+=(sender,args)=>{dlg.DialogResult=DialogResult.Yes;};
    price.Click+=(sender,args)=>{dlg.DialogResult=DialogResult.No;};
    dlg.Controls.AddRange(new Control[]{message,quantity,price,cancel});
    var choice=dlg.ShowDialog(this);
    if(choice==DialogResult.Yes)CorrectCurrentQuantity();
    else if(choice==DialogResult.No)EditProduct();
   }
  }

  // Correção de saldo físico disponível diretamente no módulo Produtos.
  // A alteração é individual, auditada e nunca reescreve itens de vendas já registradas.
  void CorrectCurrentQuantity(){
   if(grid.CurrentRow==null||!grid.Columns.Contains("codigo_interno")){MessageBox.Show("Selecione um produto na lista.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Produto invalido.");return;}
   try{
    bool byWeight=IsWeightedProduct(id);
    string product;decimal before;
    using(var conn=Open(true))
    using(var cmd=new SQLiteCommand("SELECT name,COALESCE(stock,0) FROM products WHERE id=@id",conn)){
     cmd.Parameters.AddWithValue("@id",id);
     using(var rd=cmd.ExecuteReader()){
      if(!rd.Read())throw new Exception("Produto nao localizado.");
      product=Convert.ToString(rd[0]);before=Convert.ToDecimal(rd[1]);
     }
    }
    using(var dlg=new StyledDialogForm{Text="Conferir estoque real",Width=600,Height=330,MinimumSize=new Size(540,300),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
     var name=new Label{Text=product+" | Atual: "+before.ToString("N3"),Left=18,Top=16,Width=535,Height=50,Font=new Font("Segoe UI",12,FontStyle.Bold)};
     var lbl=new Label{Text="Quantidade REAL conferida:",Left=18,Top=75,Width=250,Height=26};
     var qty=new NumericUpDown{Name="amzgCorrectQuantityValue",Left=273,Top=73,Width=250,
      DecimalPlaces=byWeight?3:0,Increment=byWeight?0.001m:1m,Maximum=10000000m,Minimum=0m,
      Value=Math.Max(0m,Math.Min(10000000m,byWeight?before:Math.Round(before,0,MidpointRounding.AwayFromZero)))};
     var why=new Label{Text="Motivo da correção:",Left=18,Top=119,Width=250,Height=25};
     var reason=new TextBox{Name="amzgCorrectQuantityReason",Left=18,Top=150,Width=505,MaxLength=250};
     var confirm=new Button{Name="amzgCorrectQuantityConfirm",Text="Salvar com auditoria",Left=18,Top=214,Width=245,Height=39};
     var cancel=new Button{Name="amzgCorrectQuantityCancel",Text="Cancelar",Left=280,Top=214,Width=243,Height=39,DialogResult=DialogResult.Cancel};
     confirm.Click+=(sender,args)=>{
      if(string.IsNullOrWhiteSpace(reason.Text)){MessageBox.Show("Informe o motivo da correção de estoque.");return;}
      dlg.DialogResult=DialogResult.OK;dlg.Close();
     };
     dlg.Controls.AddRange(new Control[]{name,lbl,qty,why,reason,confirm,cancel});
     if(dlg.ShowDialog(this)!=DialogResult.OK)return;
     if(string.IsNullOrWhiteSpace(reason.Text)){MessageBox.Show("Informe o motivo da correção de estoque.");return;}
     decimal after=qty.Value;
     if(after==before){MessageBox.Show("A quantidade nao mudou.");return;}
     string format=byWeight?"N3":"N0";
     if(MessageBox.Show("Produto: "+product+"\nAnterior: "+before.ToString(format)+"\nNovo: "+after.ToString(format)+"\nMotivo: "+reason.Text.Trim()+"\n\nConfirmar alteração no estoque?","Conferir estoque",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
     string backup;
     using(var conn=Open(false)){
      backup=CreateStockBackup(conn,"antes-corrigir-estoque");
      using(var tx=conn.BeginTransaction()){
       decimal current;
       using(var check=new SQLiteCommand("SELECT COALESCE(stock,0) FROM products WHERE id=@id",conn,tx)){
        check.Parameters.AddWithValue("@id",id);object obj=check.ExecuteScalar();
        if(obj==null)throw new Exception("Produto excluido ou indisponivel.");
        current=Convert.ToDecimal(obj);
       }
       if(current!=before)throw new Exception("Quantidade alterada por outra operacao. Atualize a lista.");
       int oldAuth;string oldOperation;
       using(var control=new SQLiteCommand("SELECT authorized,operation FROM runtime_operation_context WHERE id=1",conn,tx))
       using(var rd=control.ExecuteReader()){
        if(!rd.Read())throw new Exception("Controle de estoque nao encontrado.");
        oldAuth=Convert.ToInt32(rd[0]);oldOperation=Convert.ToString(rd[1]);
       }
       using(var auth=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=1,operation='AJUSTE_ESTOQUE_VENDAS_ANOTADAS' WHERE id=1",conn,tx))
        if(auth.ExecuteNonQuery()!=1)throw new Exception("Nao foi possivel autorizar ajuste auditado.");
       using(var update=new SQLiteCommand("UPDATE products SET stock=@stock WHERE id=@id AND stock=@old",conn,tx)){
        update.Parameters.AddWithValue("@stock",after);update.Parameters.AddWithValue("@id",id);
        update.Parameters.AddWithValue("@old",before);
        if(update.ExecuteNonQuery()!=1)throw new Exception("Estoque mudou durante a operacao.");
       }
       using(var audit=new SQLiteCommand("INSERT INTO stock_audit_log(product_id,product_name,barcode,event_type,quantity_before,quantity_after,quantity_delta,reference_type,reason) SELECT id,name,COALESCE(barcode,''),'AJUSTE_MANUAL',@before,@after,@delta,'ESTOQUE',@reason FROM products WHERE id=@id",conn,tx)){
        audit.Parameters.AddWithValue("@before",before);audit.Parameters.AddWithValue("@after",after);audit.Parameters.AddWithValue("@delta",after-before);
        audit.Parameters.AddWithValue("@reason",reason.Text.Trim());audit.Parameters.AddWithValue("@id",id);
        if(audit.ExecuteNonQuery()!=1)throw new Exception("Falha na auditoria do ajuste.");
       }
       using(var restore=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=@auth,operation=@op WHERE id=1",conn,tx)){
        restore.Parameters.AddWithValue("@auth",oldAuth);restore.Parameters.AddWithValue("@op",oldOperation);
        if(restore.ExecuteNonQuery()!=1)throw new Exception("Nao foi possivel restaurar protecao de estoque.");
       }
       tx.Commit();
      }
     }
     LoadProducts();
     info.Text="Quantidade corrigida e auditada. Backup: "+System.IO.Path.GetFileName(backup);
    }
   }catch(Exception ex){MessageBox.Show("Estoque não alterado: "+ex.Message,"Produtos",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }

  // Calculadora independente dos valores do cadastro: nada e salvo ao calcular.
  // Somente os botoes Aplicar transferem explicitamente o resultado ao campo escolhido.
  Control ProductSideCalculator(NumericUpDown cost,NumericUpDown price){
   var side=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(243,248,255),Padding=new Padding(12),AutoScroll=true};
   var content=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=4,RowCount=11};
   for(int i=0;i<4;i++)content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
   for(int i=0;i<11;i++)content.RowStyles.Add(new RowStyle(SizeType.Absolute,i==0?38:i==1?64:i==10?52:49));
   var title=new Label{Text="CALCULADORA",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,
    Font=new Font("Segoe UI",13,FontStyle.Bold),ForeColor=Color.FromArgb(20,69,147)};
   content.Controls.Add(title,0,0);content.SetColumnSpan(title,4);
   var display=new TextBox{Dock=DockStyle.Fill,ReadOnly=true,Text="0",TextAlign=HorizontalAlignment.Right,
    Font=new Font("Segoe UI",23,FontStyle.Bold),BackColor=Color.White,ForeColor=Color.FromArgb(20,50,95)};
   content.Controls.Add(display,0,1);content.SetColumnSpan(display,4);
   decimal memory=0,stored=0;
   string operation="";
   bool newEntry=true,afterEquals=false;
   var culture=System.Globalization.CultureInfo.CurrentCulture;
   Func<decimal,string> format=x=>x.ToString("0.########",culture);
   Func<decimal> current=()=>{
    decimal number;
    return decimal.TryParse(display.Text,System.Globalization.NumberStyles.Number,culture,out number)?number:0m;
   };
   Action<decimal> show=x=>{display.Text=format(x);};
   Action<string> error=message=>MessageBox.Show(message,"Calculadora do produto",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   Func<decimal,decimal,string,decimal> compute=(left,right,op)=>{
    switch(op){
     case "+":return left+right;
     case "-":return left-right;
     case "×":return left*right;
     case "÷":if(right==0)throw new DivideByZeroException("Não é possível dividir por zero.");return left/right;
     default:return right;
    }
   };
   Action<string> press=key=>{
    try{
     if(key.Length==1&&key[0]>='0'&&key[0]<='9'){
      if(newEntry||afterEquals){display.Text=key;newEntry=false;afterEquals=false;}
      else if(display.Text=="0")display.Text=key;
      else display.Text+=key;
      return;
     }
     if(key==","){
      if(newEntry||afterEquals){display.Text="0";newEntry=false;afterEquals=false;}
      if(!display.Text.Contains(culture.NumberFormat.NumberDecimalSeparator))
       display.Text+=culture.NumberFormat.NumberDecimalSeparator;
      return;
     }
     if(key=="C"){stored=0;operation="";display.Text="0";newEntry=true;afterEquals=false;return;}
     if(key=="CE"){display.Text="0";newEntry=true;return;}
     if(key=="⌫"){
      if(newEntry||display.Text.Length<=1){display.Text="0";newEntry=true;return;}
      display.Text=display.Text.Substring(0,display.Text.Length-1);
      if(display.Text=="-"||display.Text=="")display.Text="0";
      return;
     }
     if(key=="±"){show(-current());newEntry=false;return;}
     if(key=="%"){show(current()/100m);newEntry=false;return;}
     if(key=="x²"){decimal x=current();show(x*x);newEntry=false;return;}
     if(key=="√"){
      decimal x=current();if(x<0){error("A raiz quadrada de número negativo não está disponível.");return;}
      show((decimal)Math.Sqrt((double)x));newEntry=false;return;
     }
     if(key=="1/x"){
      decimal x=current();if(x==0){error("Não é possível dividir por zero.");return;}
      show(1m/x);newEntry=false;return;
     }
     if(key=="MC"){memory=0;return;}
     if(key=="MR"){show(memory);newEntry=false;afterEquals=false;return;}
     if(key=="M+"){memory+=current();return;}
     if(key=="M-"){memory-=current();return;}
     if(key=="="){
      if(operation!=""){
       decimal value=compute(stored,current(),operation);
       show(value);stored=value;operation="";
      }
      newEntry=true;afterEquals=true;return;
     }
     if(key=="+"||key=="-"||key=="×"||key=="÷"){
      if(operation!=""&&!newEntry){stored=compute(stored,current(),operation);show(stored);}
      else stored=current();
      operation=key;newEntry=true;afterEquals=false;return;
     }
    }catch(OverflowException){error("O resultado é grande demais para a calculadora.");}
     catch(DivideByZeroException ex){error(ex.Message);}
    };
   string[,] buttons={
    {"MC","MR","M+","M-"},
    {"C","CE","⌫","÷"},
    {"7","8","9","×"},
    {"4","5","6","-"},
    {"1","2","3","+"},
    {"±","0",",","="},
    {"%","√","x²","1/x"}
   };
   for(int row=0;row<7;row++)
    for(int col=0;col<4;col++){
     string key=buttons[row,col];
     var button=new Button{Text=key,Dock=DockStyle.Fill,Margin=new Padding(3),Font=new Font("Segoe UI",12,FontStyle.Bold),
      FlatStyle=FlatStyle.Flat,BackColor=(key=="="?Color.FromArgb(190,38,54):key=="+"||key=="-"||key=="×"||key=="÷"?Color.FromArgb(22,75,160):Color.White),
      ForeColor=(key=="="||key=="+"||key=="-"||key=="×"||key=="÷")?Color.White:Color.FromArgb(20,57,107)};
     button.FlatAppearance.BorderSize=0;
     button.Click+=(sender,args)=>press(key);
     content.Controls.Add(button,col,row+2);
    }
   var label=new Label{Text="O resultado só altera custo ou preço quando você clicar em Aplicar.",Dock=DockStyle.Fill,
    TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",9),ForeColor=Color.FromArgb(54,73,102)};
   content.Controls.Add(label,0,9);content.SetColumnSpan(label,4);
   var toCost=new Button{Text="Aplicar no Custo",Dock=DockStyle.Fill,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White,Font=new Font("Segoe UI",10,FontStyle.Bold)};
   var toPrice=new Button{Text="Aplicar no Preço",Dock=DockStyle.Fill,BackColor=Color.FromArgb(190,38,54),ForeColor=Color.White,Font=new Font("Segoe UI",10,FontStyle.Bold)};
   Action<NumericUpDown> apply=field=>{
    decimal value=current();
    if(value<field.Minimum||value>field.Maximum){error("Resultado fora do limite permitido para este campo.");return;}
    field.Value=Math.Round(value,field.DecimalPlaces,MidpointRounding.AwayFromZero);
    field.Focus();
   };
   toCost.Click+=(sender,args)=>apply(cost);
   toPrice.Click+=(sender,args)=>apply(price);
   content.Controls.Add(toCost,0,10);content.SetColumnSpan(toCost,2);
   content.Controls.Add(toPrice,2,10);content.SetColumnSpan(toPrice,2);
   side.Controls.Add(content);
   return side;
  }
  void AttachProductCalculator(Form form,TableLayoutPanel fields,Control cost,Control price){
   // A calculadora antiga nao ocupa mais a lateral. Botao global abre a do Inicio.
   fields.Dock=DockStyle.Fill;
   form.Controls.Add(fields);
  }
  // Precificacao automatica: margem e calculada sobre a receita, nao sobre o custo.
  void AttachRealPricing(Form form,NumericUpDown cost,NumericUpDown price){
   AttachRealPricingCore(form,()=>cost.Value,()=>price.Value,v=>price.Value=v,price.Maximum,
    h=>cost.ValueChanged+=h,h=>price.ValueChanged+=h,()=>true);
  }
  void AttachRealPricing(Form form,ProductEntryNumber cost,ProductEntryNumber price){
   AttachRealPricingCore(form,()=>cost.Value,()=>price.Value,v=>price.Value=v,price.Maximum,
    h=>cost.ValueChanged+=h,h=>price.ValueChanged+=h,()=>cost.CommitInput(true)&&price.CommitInput(false));
  }
  void AttachRealPricingCore(Form form,Func<decimal> costValue,Func<decimal> priceValue,Action<decimal> setPrice,decimal maxPrice,Action<EventHandler> onCost,Action<EventHandler> onPrice,Func<bool> validate){
   var container=new Panel{Dock=DockStyle.Fill,MinimumSize=new Size(0,170),Padding=new Padding(12,7,12,7),
    BackColor=Color.FromArgb(226,239,251),AutoScroll=true};
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=8,RowCount=3};
   for(int col=0;col<8;col++)layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,12.5f));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,25));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   var extra=new NumericUpDown{DecimalPlaces=2,Maximum=1000000,Width=95};
   var fee=new NumericUpDown{DecimalPlaces=2,Maximum=99,Width=85,Value=3};
   var tax=new NumericUpDown{DecimalPlaces=2,Maximum=99,Width=85};
   var margin=new NumericUpDown{DecimalPlaces=2,Maximum=95,Width=85,Value=25};
   var names=new[]{"Despesas R$","Taxas %","Impostos %","Margem desejada %"};
   var controls=new NumericUpDown[]{extra,fee,tax,margin};
   for(int k=0;k<4;k++){
    layout.Controls.Add(new Label{Text=names[k],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
     Font=new Font("Segoe UI",9,FontStyle.Bold)},k*2,0);
    controls[k].Dock=DockStyle.Fill;
    layout.Controls.Add(controls[k],k*2,1);
   }
   var result=new Label{Dock=DockStyle.Fill,Font=new Font("Segoe UI",10,FontStyle.Bold),
    ForeColor=Color.FromArgb(20,73,158),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
   layout.SetColumnSpan(result,6);layout.Controls.Add(result,0,2);
   var apply=new Button{Text="Aplicar preco sugerido",Dock=DockStyle.Fill,
    BackColor=Color.FromArgb(21,85,157),ForeColor=Color.White};
   layout.SetColumnSpan(apply,2);layout.Controls.Add(apply,6,2);
   decimal suggested=0m;
   Action update=()=>{
    decimal baseCost=costValue()+extra.Value;
    decimal rate=(fee.Value+tax.Value+margin.Value)/100m;
    if(baseCost<=0||rate>=1m){
     suggested=0;apply.Enabled=false;
     result.Text=baseCost<=0?"Informe o custo do produto.":"Margem + taxas + impostos devem ser menores que 100%.";
     return;
    }
    suggested=Math.Round(baseCost/(1m-rate),2,MidpointRounding.AwayFromZero);
    decimal currentProfit=priceValue()*(1m-(fee.Value+tax.Value)/100m)-baseCost;
    decimal currentMargin=priceValue()>0?currentProfit/priceValue()*100m:0m;
    decimal markup=baseCost>0?(priceValue()/baseCost-1m)*100m:0m;
    result.Text="Sugestao: R$ "+suggested.ToString("N2")+
     "  |  Lucro atual: R$ "+currentProfit.ToString("N2")+
     "  |  Margem: "+currentMargin.ToString("N1")+"%  |  Markup: "+markup.ToString("N1")+"%";
    apply.Enabled=suggested<=maxPrice;
   };
   foreach(var field in controls)field.ValueChanged+=(sender,args)=>update();
   onCost((sender,args)=>update());
   onPrice((sender,args)=>update());
   apply.Click+=(sender,args)=>{
    if(suggested<=0||suggested>maxPrice)return;
    if(!validate())return;
    update();
    if(suggested>0&&suggested<=maxPrice)setPrice(suggested);
   };
   container.Controls.Add(layout);
   // Calculadora integrada ao formulario rolavel, sem cobrir os campos.
   var productPanel=form.Controls.OfType<TableLayoutPanel>().FirstOrDefault();
   if(productPanel!=null){
    int row=productPanel.RowCount;
    productPanel.RowCount=row+1;
    productPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,185));
    productPanel.Controls.Add(container,0,row);
    productPanel.SetColumnSpan(container,2);
   }else{
    container.Dock=DockStyle.Bottom;container.Height=180;
    form.Controls.Add(container);
   }
   update();
  }
  void EditProduct(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id)){MessageBox.Show("Produto inválido.");return;}
   using(var c=Open()){
    var columns=ProductColumns(c);
    string expiryCol=columns.Contains("expiry_date")?"expiry_date":columns.Contains("expiration_date")?"expiration_date":columns.Contains("validade")?"validade":null;
    string weightCol=columns.Contains("sold_by_weight")?"sold_by_weight":columns.Contains("is_weighted")?"is_weighted":columns.Contains("por_peso")?"por_peso":null;
    string extra=(columns.Contains("brand")?",brand":"")+(columns.Contains("category")?",category":"")+(expiryCol!=null?",\""+expiryCol+"\" AS saved_expiry":"")+(weightCol!=null?",\""+weightCol+"\" AS saved_weight":"");
    using(var q=new SQLiteCommand("SELECT barcode,name,price,cost,stock"+extra+" FROM products WHERE id=@id",c)){
     q.Parameters.AddWithValue("@id",id);
     using(var r=q.ExecuteReader()){
      if(!r.Read()){MessageBox.Show("Produto não encontrado.");return;}
      string oldCode=Convert.ToString(r["barcode"]);
      string oldName=Convert.ToString(r["name"]);
      decimal oldPrice=Convert.ToDecimal(r["price"]);
      decimal oldCost=Convert.ToDecimal(r["cost"]);decimal oldStock=Convert.ToDecimal(r["stock"]==DBNull.Value?0:r["stock"]);
      string oldBrand=columns.Contains("brand")?Convert.ToString(r["brand"]):"";
      string oldCategory=columns.Contains("category")?Convert.ToString(r["category"]):"";
      DateTime oldExpiry=DateTime.Today;bool hasExpiry=expiryCol!=null&&DateTime.TryParse(Convert.ToString(r["saved_expiry"]),out oldExpiry);
      bool oldWeight=weightCol!=null&&r["saved_weight"]!=DBNull.Value&&Convert.ToString(r["saved_weight"])!="0";
      using(var form=new StyledDialogForm {Text="Editar produto #"+id,Width=1120,Height=820,MinimumSize=new Size(780,580),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.Sizable,MaximizeBox=true}){
       var panel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=14,Padding=new Padding(12),AutoScroll=true};
       panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,175));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
       var code=new TextBox {Text=oldCode};var name=new TextBox {Text=oldName,Multiline=false,Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top};
       var brand=new TextBox {Text=oldBrand,Enabled=columns.Contains("brand")};
       var category=new TextBox {Text=oldCategory,Enabled=columns.Contains("category")};
       var expiry=new DateTimePicker {Format=DateTimePickerFormat.Short,ShowCheckBox=true,Checked=hasExpiry,Enabled=expiryCol!=null};
       if(hasExpiry)expiry.Value=oldExpiry;
       var byWeight=new CheckBox {Text="Vendido por peso (kg)",AutoSize=true,Checked=oldWeight,Enabled=weightCol!=null};
       var price=new NumericUpDown {DecimalPlaces=2,Maximum=1000000,Value=oldPrice};
       var cost=new NumericUpDown {DecimalPlaces=2,Maximum=1000000,Value=oldCost};
       var stock=new NumericUpDown {DecimalPlaces=oldWeight?3:0,Increment=oldWeight?0.001M:1M,Maximum=10000000,Value=Math.Max(0,oldWeight?oldStock:Math.Round(oldStock,0,MidpointRounding.AwayFromZero)),ReadOnly=true};
       var addQty=new NumericUpDown {DecimalPlaces=oldWeight?3:0,Increment=oldWeight?0.001M:1M,Maximum=10000000,Minimum=0,Value=0};
       byWeight.CheckedChanged+=(sender,args)=>{
        decimal oldAdd=addQty.Value;
        int places=byWeight.Checked?3:0;
        stock.DecimalPlaces=places;stock.Increment=byWeight.Checked?0.001M:1M;
        addQty.DecimalPlaces=places;addQty.Increment=byWeight.Checked?0.001M:1M;
        if(!byWeight.Checked)addQty.Value=Math.Max(0m,Math.Round(oldAdd,0,MidpointRounding.AwayFromZero));
       };
       
       Control[] fields={code,name,stock,addQty,cost,price,brand,category,expiry,byWeight};string[] labels={"Código de barras","Descrição do produto","Quantidade atual","Adicionar quantidade","Custo do produto","Preço de venda","Marca","Categoria","Validade","Tipo de venda"};
       for(int i=0;i<fields.Length;i++){panel.Controls.Add(new Label {Text=labels[i],AutoSize=true},0,i);panel.Controls.Add(fields[i],1,i);}
       // Descrição: comprimento horizontal até o limite da coluna; altura normal de um campo.
       
       code.Width=160;brand.Width=160;category.Width=160;name.Multiline=false;name.AutoSize=true;name.Dock=DockStyle.Top;
       var save=new Button {Text="Salvar alterações",Width=165,Height=38,BackColor=Color.FromArgb(20,69,147),ForeColor=Color.White};
       save.Click+=(s,e)=>{
        if(string.IsNullOrWhiteSpace(name.Text)){MessageBox.Show("Informe a descrição.");return;}
        try{
         using(var dbconn=Open(false)){
          using(var duplicate=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE barcode=@barcode AND id<>@id AND @barcode<>''",dbconn)){
           duplicate.Parameters.AddWithValue("@barcode",code.Text.Trim());duplicate.Parameters.AddWithValue("@id",id);
           if(Convert.ToInt64(duplicate.ExecuteScalar())>0)throw new Exception("Código de barras já utilizado por outro produto.");
          }
          string backup=db+".antes-editar-produto-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
          using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=backup}.ToString())){
           copy.Open();dbconn.BackupDatabase(copy,"main","main",-1,null,0);
          }
          string optional=(columns.Contains("brand")?",brand=@brand":"")+(columns.Contains("category")?",category=@category":"")+(expiryCol!=null?",\""+expiryCol+"\"=@expiry":"")+(weightCol!=null?",\""+weightCol+"\"=@weight":"");
          using(var tx=dbconn.BeginTransaction())using(var update=new SQLiteCommand("UPDATE products SET barcode=@barcode,name=@name,price=@price,cost=@cost"+optional+" WHERE id=@id",dbconn,tx)){
           update.Parameters.AddWithValue("@barcode",code.Text.Trim());update.Parameters.AddWithValue("@name",name.Text.Trim());update.Parameters.AddWithValue("@price",price.Value);update.Parameters.AddWithValue("@cost",cost.Value);update.Parameters.AddWithValue("@id",id);
           if(columns.Contains("brand"))update.Parameters.AddWithValue("@brand",brand.Text.Trim());
           if(columns.Contains("category"))update.Parameters.AddWithValue("@category",category.Text.Trim());
           if(expiryCol!=null)update.Parameters.AddWithValue("@expiry",expiry.Checked?(object)expiry.Value.ToString("yyyy-MM-dd"):DBNull.Value);
           if(weightCol!=null)update.Parameters.AddWithValue("@weight",byWeight.Checked?1:0);
           if(update.ExecuteNonQuery()!=1)throw new Exception("Produto não atualizado.");
           tx.Commit();
          }
         }
         form.DialogResult=DialogResult.OK;form.Close();
        }catch(Exception ex){MessageBox.Show(ex.Message,"Alteração não salva",MessageBoxButtons.OK,MessageBoxIcon.Error);}
       };
       // Uma linha por campo. Calculadora e salvar ficam em linhas proprias,
       // evitando controles sobrepostos e cortes em resolucoes menores.
       for(int row=0;row<10;row++)panel.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
       panel.RowStyles.Add(new RowStyle(SizeType.Absolute,92));
       panel.RowStyles.Add(new RowStyle(SizeType.Absolute,92));
       panel.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
       panel.RowStyles.Add(new RowStyle(SizeType.Absolute,20));
       panel.Controls.Add(new Label{Text="Lucro e porcentagem",AutoSize=true},0,10);
       panel.Controls.Add(ProfitCalculator(cost,price,stock),1,10);
       panel.Controls.Add(new Label{Text="Simular lucro",AutoSize=true},0,11);
       panel.Controls.Add(ProfitCalculator(cost,price,stock),1,11);
       panel.Controls.Add(save,1,12);
       foreach(Control field in fields){
        field.Margin=new Padding(3,4,3,4);
        field.Anchor=field==name?AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top:AnchorStyles.Left|AnchorStyles.Top;
       }
       code.Width=260;stock.Width=160;addQty.Width=160;cost.Width=160;price.Width=160;
       brand.Width=270;category.Width=270;expiry.Width=190;
       name.MinimumSize=new Size(250,25);
       StyleDialog(form,panel);AttachProductCalculator(form,panel,cost,price);AttachRealPricing(form,cost,price);
       if(form.ShowDialog(this)==DialogResult.OK){LoadProducts();if(addQty.Value>0)AddQuantityForProduct(id,name.Text,addQty.Value);}
      }
     }
    }
   }
  }
  void CopySelectedBarcode(){
   if(grid.CurrentRow==null||!grid.Columns.Contains("codigo_barras")){MessageBox.Show("Selecione um produto.");return;}
   string barcode=Convert.ToString(grid.CurrentRow.Cells["codigo_barras"].Value).Trim();
   if(barcode.Length==0){MessageBox.Show("Produto sem código de barras.");return;}
   try{Clipboard.SetText(barcode);info.Text="  Código de barras copiado: "+barcode;}
   catch(Exception ex){MessageBox.Show("Não foi possível copiar: "+ex.Message);}
  }
  void ShowSelectedProductDetails(){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto.");return;}
   var lines=new List<string>();
   foreach(DataGridViewCell cell in grid.CurrentRow.Cells){
    if(!cell.OwningColumn.Visible)continue;
    string name=cell.OwningColumn.HeaderText.Replace("_"," ");
    string value=cell.Value==null||cell.Value==DBNull.Value?"—":Convert.ToString(cell.Value);
    lines.Add(name+": "+value);
   }
   MessageBox.Show(string.Join("\n",lines),"Detalhes do produto",MessageBoxButtons.OK,MessageBoxIcon.Information);
  }
  // Pesquisa independente: bases publicas distintas e links para conferencia manual.
  static BarcodeProductData LookupOtherFacts(string barcode,string host){
   System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
   string url="https://"+host+"/api/v2/product/"+Uri.EscapeDataString(barcode)+".json?fields=product_name_pt,product_name,brands,categories,status";
   using(var client=new ProductLookupWebClient()){
    client.Encoding=System.Text.Encoding.UTF8;
    client.Headers[System.Net.HttpRequestHeader.UserAgent]="ArmazemGratidao/1.0 (research center)";
    string json;
    try{json=client.DownloadString(url);}
    catch(System.Net.WebException ex){
     var response=ex.Response as System.Net.HttpWebResponse;
     if(response!=null&&response.StatusCode==System.Net.HttpStatusCode.NotFound)return null;
     throw;
    }
    if(!System.Text.RegularExpressions.Regex.IsMatch(json,"\\\"status\\\"\\s*:\\s*1(?:\\D|$)"))return null;
    string name=JsonProductField(json,"product_name_pt");
    if(string.IsNullOrWhiteSpace(name))name=JsonProductField(json,"product_name");
    if(string.IsNullOrWhiteSpace(name))return null;
    return new BarcodeProductData{Name=name,Brand=JsonProductField(json,"brands"),Category=JsonProductField(json,"categories")};
   }
  }
  void OpenFiscalResearchCenter(string initialBarcode,string initialName){
   string barcode=initialBarcode??"",product=initialName??"";
   if(initialBarcode==null&&grid.CurrentRow!=null){
    long id;
    if(long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id))
     using(var cn=Open())
     using(var cmd=new SQLiteCommand("SELECT barcode,name FROM products WHERE id=@id",cn)){
      cmd.Parameters.AddWithValue("@id",id);
      using(var rd=cmd.ExecuteReader())if(rd.Read()){
       barcode=Convert.ToString(rd["barcode"]);product=Convert.ToString(rd["name"]);
      }
     }
   }
   using(var dlg=new StyledDialogForm{Text="Pesquisa fiscal | NCM e tributacao",Width=810,Height=560,MinimumSize=new Size(560,410),StartPosition=FormStartPosition.CenterParent}){
    var top=new FlowLayoutPanel{Dock=DockStyle.Top,Height=85,AutoScroll=true,WrapContents=true,Padding=new Padding(8)};
    var name=new TextBox{Width=380,Text=product};
    var code=new TextBox{Width=160,Text=barcode};
    top.Controls.Add(new Label{Text="Produto",AutoSize=true});top.Controls.Add(name);
    top.Controls.Add(new Label{Text="EAN",AutoSize=true});top.Controls.Add(code);
    // Ficha de conferência fiscal: campos de trabalho, sem aplicar tributação automaticamente.
    var fiscalFields=new FlowLayoutPanel{Dock=DockStyle.Top,Height=125,WrapContents=true,AutoScroll=true,Padding=new Padding(6)};
    var regime=new ComboBox{Width=160,DropDownStyle=ComboBoxStyle.DropDownList};
    regime.Items.AddRange(new object[]{"MEI - SIMEI (CRT 4)","Simples Nacional (CRT 1)","Excesso de sublimite","Regime normal","A confirmar"});
    regime.SelectedIndex=0;
    var uf=new ComboBox{Width=70,DropDownStyle=ComboBoxStyle.DropDownList};
    uf.Items.AddRange(new object[]{"AC","AL","AP","AM","BA","CE","DF","ES","GO","MA","MT","MS","MG","PA","PB","PR","PE","PI","RJ","RN","RS","RO","RR","SC","SP","SE","TO"});
    uf.SelectedItem="SP";
    var operation=new ComboBox{Width=185,DropDownStyle=ComboBoxStyle.DropDownList};
    operation.Items.AddRange(new object[]{"Venda interna consumidor","Venda interestadual","Compra para revenda","Devolucao","Outra operacao"});
    operation.SelectedIndex=0;
    var ncmCode=new TextBox{Width=100,MaxLength=8};
    var cestCode=new TextBox{Width=95,MaxLength=7};
    var cfopCode=new TextBox{Width=75,MaxLength=4};
    var csosnCode=new ComboBox{Width=100,DropDownStyle=ComboBoxStyle.DropDownList};
    csosnCode.Items.AddRange(new object[]{"A confirmar","102","300"});
    csosnCode.SelectedIndex=0;
    regime.SelectedIndexChanged+=(sender,args)=>{
     csosnCode.Items.Clear();
     if(regime.SelectedIndex==0)
      csosnCode.Items.AddRange(new object[]{"A confirmar","102","300"});
     else
      csosnCode.Items.AddRange(new object[]{"A confirmar","101","102","103","201","202","203","300","400","500","900"});
     csosnCode.SelectedIndex=0;
    };

    var cstIbs=new TextBox{Width=80,MaxLength=3};
    var classTrib=new TextBox{Width=100,MaxLength=6};
    Action<string,Control> field=(caption,control)=>{
     fiscalFields.Controls.Add(new Label{Text=caption,AutoSize=true,Padding=new Padding(2,8,0,0)});
     fiscalFields.Controls.Add(control);
    };
    field("Regime",regime);field("UF",uf);field("Operacao",operation);
    field("NCM",ncmCode);field("CEST",cestCode);field("CFOP",cfopCode);
    field("CSOSN",csosnCode);field("CST IBS/CBS",cstIbs);field("cClassTrib",classTrib);
    var info=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Font=new Font("Segoe UI",10),
     Text="PESQUISA FISCAL - CONFERENCIA OBRIGATORIA\r\n\r\nNCM (8 digitos): verificar classificacao, composicao e embalagem no Classif da Receita.\r\nCEST: verificar se o produto se enquadra em segmento sujeito a substituicao tributaria.\r\nCFOP: depende da operacao, nao somente do produto.\r\nCST / CSOSN: depende do regime tributario e do tratamento aplicavel.\r\nICMS / ICMS-ST / FCP: verificar regras do estado e da operacao.\r\nPIS / Cofins / IPI: verificar regime e legislacao especifica.\r\nIBS / CBS: conferir CST e cClassTrib nas tabelas vigentes da NF-e.\r\n\r\nNenhum codigo ou aliquota e atribuido automaticamente.\r\nA ausencia de resultado na pesquisa nao significa isencao."};
    info.Text+="\r\n\r\nMEI (CRT 4): para NFC-e, a regra de validacao oficial admite CSOSN 102 ou 300 e CFOP 5102 em operacoes internas comuns.\r\nOs codigos dependem do documento fiscal, da operacao e da UF; nao copiar automaticamente regras de ME/EPP para MEI.\r\nExemplo nao e classificacao definitiva. Confirme com contador e SEFAZ antes de emitir.";
    var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=102,AutoScroll=true,WrapContents=true,Padding=new Padding(8)};
    var classif=new Button{Text="CLASSIF RECEITA / NCM",Width=205,Height=36};
    classif.Click+=(sender,args)=>System.Diagnostics.Process.Start("https://portalunico.siscomex.gov.br/classif/");
    var nfe=new Button{Text="TABELAS OFICIAIS NF-e",Width=200,Height=36};
    nfe.Click+=(sender,args)=>System.Diagnostics.Process.Start("https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=/NJarYc9nus=");
    var google=new Button{Text="PESQUISAR PRODUTO + NCM",Width=225,Height=36};
    google.Click+=(sender,args)=>{
     string query=(name.Text+" "+code.Text+" NCM classificacao fiscal").Trim();
     if(query.Length>0)System.Diagnostics.Process.Start("https://www.google.com/search?q="+Uri.EscapeDataString(query));
    };
    var exportReview=new Button{Text="EXPORTAR FICHA FISCAL",Width=200,Height=36};
    exportReview.Click+=(sender,args)=>{
     if(ncmCode.Text.Length>0&&!System.Text.RegularExpressions.Regex.IsMatch(ncmCode.Text,@"^\d{8}$")){
      MessageBox.Show("NCM deve ter 8 digitos.");return;
     }
     if(cfopCode.Text.Length>0&&!System.Text.RegularExpressions.Regex.IsMatch(cfopCode.Text,@"^\d{4}$")){
      MessageBox.Show("CFOP deve ter 4 digitos.");return;
     }
     using(var save=new SaveFileDialog{Title="Exportar ficha fiscal para conferencia",Filter="CSV (*.csv)|*.csv",FileName="ficha-fiscal-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"}){
      if(save.ShowDialog(dlg)!=DialogResult.OK)return;
      Func<string,string> csv=value=>"\""+(value??"").Replace("\"","\"\"")+"\"";
      var values=new[]{name.Text,code.Text,Convert.ToString(regime.SelectedItem),Convert.ToString(uf.SelectedItem),
       Convert.ToString(operation.SelectedItem),ncmCode.Text,cestCode.Text,cfopCode.Text,
       Convert.ToString(csosnCode.SelectedItem),cstIbs.Text,classTrib.Text,"PENDENTE DE VALIDACAO FISCAL"};
      var header="Produto;EAN;Regime;UF;Operacao;NCM;CEST;CFOP;CSOSN;CST_IBS_CBS;cClassTrib;Status";
      System.IO.File.WriteAllText(save.FileName,header+Environment.NewLine+string.Join(";",values.Select(csv)),
       new System.Text.UTF8Encoding(true));
      MessageBox.Show("Ficha exportada para conferencia. Nenhum tributo foi aplicado ao cadastro.");
     }
    };
    var close=new Button{Text="FECHAR",Width=95,Height=36};
    close.Click+=(sender,args)=>dlg.Close();
    actions.Controls.Add(classif);actions.Controls.Add(nfe);actions.Controls.Add(google);actions.Controls.Add(exportReview);actions.Controls.Add(close);
    dlg.Controls.Add(info);dlg.Controls.Add(actions);dlg.Controls.Add(fiscalFields);dlg.Controls.Add(top);
    dlg.ShowDialog(this);
   }
  }
  void OpenBarcodeResearchCenter(string initialBarcode,string initialName){
   string localBarcode=initialBarcode??"",localName=initialName??"";
   if(initialBarcode==null&&grid.CurrentRow!=null){
    long id;
    if(long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id))
     using(var cn=Open())
     using(var cmd=new SQLiteCommand("SELECT barcode,name FROM products WHERE id=@id",cn)){
      cmd.Parameters.AddWithValue("@id",id);
      using(var rd=cmd.ExecuteReader())if(rd.Read()){
       localBarcode=Convert.ToString(rd["barcode"]);localName=Convert.ToString(rd["name"]);
      }
     }
   }
   using(var dlg=new StyledDialogForm{Text="Central de pesquisa de produtos e codigos de barras",Width=840,Height=620,MinimumSize=new Size(590,420),StartPosition=FormStartPosition.CenterParent}){
    var top=new FlowLayoutPanel{Dock=DockStyle.Top,Height=115,WrapContents=true,AutoScroll=true,Padding=new Padding(8)};
    var code=new TextBox{Width=190,Text=localBarcode};
    var name=new TextBox{Width=270,Text=localName};
    top.Controls.Add(new Label{Text="Codigo de barras:",AutoSize=true,Padding=new Padding(0,8,0,0)});
    top.Controls.Add(code);
    top.Controls.Add(new Label{Text="Descricao:",AutoSize=true,Padding=new Padding(0,8,0,0)});
    top.Controls.Add(name);
    var category=new ComboBox{Width=225,DropDownStyle=ComboBoxStyle.DropDownList};
    category.Items.AddRange(new object[]{"Todas as categorias","Tabaco, fumo e palheiro","Ferragens e materiais eletricos","Fitas, adesivos e utilidades","Alimentos e bebidas","Higiene e limpeza","Outros produtos"});
    category.SelectedIndex=0;
    top.Controls.Add(new Label{Text="Categoria:",AutoSize=true,Padding=new Padding(0,8,0,0)});
    top.Controls.Add(category);
    var results=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Font=new Font("Consolas",10),WordWrap=true};
    results.Text="Informe ou bipe um codigo e clique em PESQUISAR.\r\nAs fontes sao colaborativas e podem estar incompletas. Nenhum dado sera alterado.";
    var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=130,WrapContents=true,AutoScroll=true,Padding=new Padding(8)};
    var run=new Button{Text="PESQUISAR EM 3 BASES",Width=205,Height=36};
    var compareAll=new Button{Text="CONFRONTAR TODOS OS PRODUTOS",Width=265,Height=36};
    compareAll.Click+=async (sender,args)=>{
     compareAll.Enabled=false;
     try{
      var products=new List<Tuple<long,string,string>>();
      using(var cn=Open())
      using(var cmd=new SQLiteCommand("SELECT id,barcode,name FROM products WHERE TRIM(COALESCE(barcode,''))<>'' ORDER BY name",cn))
      using(var rd=cmd.ExecuteReader())while(rd.Read())
       products.Add(Tuple.Create(Convert.ToInt64(rd["id"]),Convert.ToString(rd["barcode"]).Trim(),Convert.ToString(rd["name"]).Trim()));
      using(var audit=new StyledDialogForm{Text="Confronto do cadastro com a internet",Width=1100,Height=680,StartPosition=FormStartPosition.CenterParent}){
       var data=new DataTable();
       foreach(string column in new[]{"ID","Codigo cadastrado","Produto cadastrado","Produto na internet","Fonte","Situacao"})data.Columns.Add(column);
       var table=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,RowHeadersVisible=false,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,DataSource=data};
       table.DataBindingComplete+=(o,e)=>{if(table.Columns.Contains("ID"))table.Columns["ID"].Visible=false;};
       var progress=new Label{Dock=DockStyle.Top,Height=36,Text="Preparando confronto...",Font=new Font("Segoe UI",10,FontStyle.Bold)};
       var closeAudit=new Button{Dock=DockStyle.Bottom,Height=40,Text="Fechar conferencia",DialogResult=DialogResult.OK};
       var fix=new Button{Dock=DockStyle.Bottom,Height=42,Text="CORRIGIR CODIGO DO PRODUTO SELECIONADO"};
       fix.Click+=(o,e)=>{
        if(table.CurrentRow==null){MessageBox.Show("Selecione o produto na tabela.");return;}
        var row=table.CurrentRow.DataBoundItem as DataRowView;
        if(row==null)return;
        long productId=Convert.ToInt64(row["ID"]);
        string oldCode=Convert.ToString(row["Codigo cadastrado"]);
        string productName=Convert.ToString(row["Produto cadastrado"]);
        using(var edit=new StyledDialogForm{Text="Corrigir codigo de barras",Width=620,Height=290,StartPosition=FormStartPosition.CenterParent}){
         var label=new Label{Dock=DockStyle.Top,Height=80,Text="Produto: "+productName+"\\nCodigo atual: "+oldCode+"\\nBipe o codigo correto abaixo:",Font=new Font("Segoe UI",10,FontStyle.Bold)};
         var scan=new TextBox{Dock=DockStyle.Top,Font=new Font("Segoe UI",14)};
         var confirm=new Button{Dock=DockStyle.Bottom,Height=44,Text="CONFIRMAR CORRECAO"};
         confirm.Click+=(x,y)=>{
          string newCode=scan.Text.Trim();
          if(!System.Text.RegularExpressions.Regex.IsMatch(newCode,@"^\\d{8,14}$")||!ValidBarcodeCheckDigit(newCode)){
           MessageBox.Show("Codigo invalido. Confira a leitura e o digito verificador.");return;
          }
          if(newCode==oldCode){MessageBox.Show("O codigo bipado ja e o codigo cadastrado.");return;}
          if(MessageBox.Show("Alterar somente o codigo de barras de\\n"+productName+"\\nDe: "+oldCode+"\\nPara: "+newCode+"?","Confirmar alteracao",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
          try{
           using(var cn=Open(false)){
            using(var check=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE barcode=@code AND id<>@id",cn)){
             check.Parameters.AddWithValue("@code",newCode);check.Parameters.AddWithValue("@id",productId);
             if(Convert.ToInt64(check.ExecuteScalar())>0)throw new Exception("Este codigo ja pertence a outro produto. Nenhuma alteracao foi feita.");
            }
            string backup=db+".antes-corrigir-codigo-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
            using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
             copy.Open();cn.BackupDatabase(copy,"main","main",-1,null,0);
            }
            using(var tx=cn.BeginTransaction())
            using(var update=new SQLiteCommand("UPDATE products SET barcode=@new WHERE id=@id AND barcode=@old",cn,tx)){
             update.Parameters.AddWithValue("@new",newCode);update.Parameters.AddWithValue("@id",productId);update.Parameters.AddWithValue("@old",oldCode);
             if(update.ExecuteNonQuery()!=1)throw new Exception("O cadastro mudou durante a conferencia. Atualize a lista.");
             tx.Commit();
            }
           }
           row["Codigo cadastrado"]=newCode;
           row["Situacao"]="CODIGO CORRIGIDO - RECONSULTAR INTERNET";
           edit.DialogResult=DialogResult.OK;
           MessageBox.Show("Codigo corrigido. Backup criado antes da alteracao.");
          }catch(Exception ex){MessageBox.Show("Correcao nao realizada: "+ex.Message);}
         };
         edit.Controls.Add(scan);edit.Controls.Add(label);edit.Controls.Add(confirm);
         edit.AcceptButton=confirm;edit.Shown+=(x,y)=>scan.Focus();
         edit.ShowDialog(audit);
        }
       };
       audit.Controls.Add(table);audit.Controls.Add(progress);audit.Controls.Add(fix);audit.Controls.Add(closeAudit);
       audit.Shown+=async (o,e)=>{
        int checkedCount=0;
        foreach(var product in products){
         if(audit.IsDisposed)break;
         string verdict,found="",source="Open Food Facts";
         if(!System.Text.RegularExpressions.Regex.IsMatch(product.Item2,@"^\d{8,14}$")||!ValidBarcodeCheckDigit(product.Item2)){
          verdict="CODIGO INVALIDO";source="Validacao GTIN";
         }else{
          try{
           var online=await System.Threading.Tasks.Task.Run(()=>LookupBarcodeProduct(product.Item2));
           if(audit.IsDisposed)break;
           if(online==null)verdict="NAO LOCALIZADO";
           else{
            found=online.Name;
            string local=SearchFold(product.Item3),remote=SearchFold(found);
            verdict=local==remote?"CONFERE":local.Contains(remote)||remote.Contains(local)?"REVISAR DESCRICAO":"DIVERGENTE - CONFERIR";
           }
          }catch(Exception){verdict="CONSULTA INDISPONIVEL";}
         }
         if(audit.IsDisposed)break;
         data.Rows.Add(product.Item1,product.Item2,product.Item3,found,source,verdict);
         checkedCount++;
         progress.Text="Conferidos "+checkedCount+" de "+products.Count+" produtos. Nenhum cadastro sera alterado.";
         if(checkedCount%10==0)await System.Threading.Tasks.Task.Delay(100);
        }
        if(!audit.IsDisposed)progress.Text="Confronto concluido: "+checkedCount+" produtos. Confira divergencias antes de corrigir.";
       };
       audit.ShowDialog(dlg);
      }
     }catch(Exception ex){MessageBox.Show("Falha no confronto: "+ex.Message);}
     finally{if(!dlg.IsDisposed)compareAll.Enabled=true;}
    };
    actions.Controls.Add(compareAll);
    var webSearch=new Button{Text="Pesquisar na Web",Width=155,Height=36};
    var gs1=new Button{Text="Consultar GS1",Width=145,Height=36};
    var ncm=new Button{Text="NCM / RECEITA",Width=145,Height=36};
    var searchByName=new Button{Text="PESQUISAR DESCRICAO",Width=205,Height=36};
    var searchImages=new Button{Text="CONFERIR IMAGENS",Width=180,Height=36};
    var close=new Button{Text="Fechar",Width=100,Height=36};
    run.Click+=async (sender,args)=>{
     string barcode=code.Text.Trim();
     if(!System.Text.RegularExpressions.Regex.IsMatch(barcode,@"^\d{8,14}$")){
      MessageBox.Show("Informe codigo numerico de 8 a 14 digitos.");return;
     }
     run.Enabled=false;
     results.Text="Pesquisando codigo "+barcode+"...\r\n";
     try{
      var sources=new[]{"Open Food Facts","Open Beauty Facts","Open Products Facts"};
      var hosts=new[]{"world.openfoodfacts.org","world.openbeautyfacts.org","world.openproductsfacts.org"};
      for(int i=0;i<hosts.Length;i++){
       string source=sources[i],host=hosts[i];
       try{
        var data=await System.Threading.Tasks.Task.Run(()=>LookupOtherFacts(barcode,host));
        if(dlg.IsDisposed)return;
        results.AppendText("\r\n"+source+": "+(data==null?"Nao localizado (nao comprova erro).":
         "\r\n  Descricao: "+data.Name+"\r\n  Marca: "+data.Brand+"\r\n  Categoria: "+data.Category+
         "\r\n  Comparacao: "+(SearchFold(name.Text)==SearchFold(data.Name)?"IGUAL":"CONFERIR"))+"\r\n");
       }catch(Exception ex){
        if(dlg.IsDisposed)return;
        results.AppendText("\r\n"+source+": indisponivel ("+ex.Message+")\r\n");
       }
      }
      results.AppendText("\r\nDigito verificador: "+(ValidBarcodeCheckDigit(barcode)?"valido":"INVALIDO")+"\r\nNao alterar cadastro sem conferir embalagem.");
     }finally{if(!dlg.IsDisposed)run.Enabled=true;}
    };
    webSearch.Click+=(sender,args)=>{
     string query=(code.Text+" "+name.Text).Trim();
     if(query.Length>0)System.Diagnostics.Process.Start("https://www.google.com/search?q="+Uri.EscapeDataString(query));
    };
    gs1.Click+=(sender,args)=>System.Diagnostics.Process.Start("https://verifiedbygs1.gs1br.org/home");
    ncm.Click+=(sender,args)=>System.Diagnostics.Process.Start("https://portalunico.siscomex.gov.br/classif/");
    searchByName.Click+=(sender,args)=>{
     string query=(name.Text+" "+code.Text+" "+(category.SelectedIndex>0?Convert.ToString(category.SelectedItem):"")+" produto marca fabricante").Trim();
     if(query.Length>0)System.Diagnostics.Process.Start("https://www.google.com/search?q="+Uri.EscapeDataString(query));
    };
    searchImages.Click+=(sender,args)=>{
     string query=(name.Text+" "+code.Text).Trim();
     if(query.Length>0)System.Diagnostics.Process.Start("https://www.google.com/search?tbm=isch&q="+Uri.EscapeDataString(query));
    };
    close.Click+=(sender,args)=>dlg.Close();
    actions.Controls.Add(run);actions.Controls.Add(searchByName);actions.Controls.Add(webSearch);actions.Controls.Add(searchImages);actions.Controls.Add(gs1);actions.Controls.Add(ncm);actions.Controls.Add(close);
    dlg.Controls.Add(results);dlg.Controls.Add(actions);dlg.Controls.Add(top);
    dlg.ShowDialog(this);
   }
  }
  async System.Threading.Tasks.Task CompareSelectedProductOnline(Button trigger){
   if(grid.CurrentRow==null){MessageBox.Show("Selecione um produto para conferir.");return;}
   long id;
   if(!long.TryParse(Convert.ToString(grid.CurrentRow.Cells["codigo_interno"].Value),out id))return;
   string code="",name="";
   using(var cn=Open())
   using(var cmd=new SQLiteCommand("SELECT barcode,name FROM products WHERE id=@id",cn)){
    cmd.Parameters.AddWithValue("@id",id);
    using(var rd=cmd.ExecuteReader()){
     if(!rd.Read())return;
     code=Convert.ToString(rd["barcode"]).Trim();
     name=Convert.ToString(rd["name"]).Trim();
    }
   }
   bool format=System.Text.RegularExpressions.Regex.IsMatch(code,@"^\d{8,14}$");
   bool checksum=format&&ValidBarcodeCheckDigit(code);
   int duplicates=0;
   if(format)using(var cn=Open())
   using(var cmd=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE TRIM(COALESCE(barcode,''))=@code",cn)){
    cmd.Parameters.AddWithValue("@code",code);
    duplicates=Convert.ToInt32(cmd.ExecuteScalar());
   }
   string prefix="CADASTRO LOCAL\r\nProduto: "+name+"\r\nCodigo: "+code+
    "\r\nFormato: "+(format?"valido":"invalido")+"\r\nDigito verificador: "+(checksum?"correto":"invalido ou nao verificavel")+
    "\r\nCadastros com este codigo: "+duplicates+"\r\n\r\n";
   if(!format||!checksum){
    MessageBox.Show(prefix+"Confira o codigo digitado ou bipado antes de consultar. Nenhum dado foi alterado.","Confrontamento de produto",MessageBoxButtons.OK,MessageBoxIcon.Warning);
    return;
   }
   try{
    trigger.Enabled=false;
    // Consultar a fonte online, mesmo quando o produto ja existe no banco local.
    var online=await System.Threading.Tasks.Task.Run(()=>LookupBarcodeProduct(code));
    if(IsDisposed)return;
    if(online==null){
     MessageBox.Show(prefix+"Nao localizado no Open Food Facts. Isso NAO comprova codigo errado.\r\nNenhum dado alterado.","Confrontamento de produto");
     return;
    }
    string a=SearchFold(name),b=SearchFold(online.Name);
    bool same=a==b;
    bool similar=!same&&(a.Contains(b)||b.Contains(a));
    string verdict=same?"DESCRICOES IGUAIS":similar?"DESCRICOES PARECIDAS - REVISAR":"DESCRICOES DIFERENTES - CONFERIR EMBALAGEM";
    MessageBox.Show(prefix+"INTERNET - Open Food Facts\r\nProduto: "+online.Name+
     "\r\nMarca: "+online.Brand+"\r\nCategoria: "+online.Category+
     "\r\n\r\nRESULTADO: "+verdict+
     (duplicates>1?"\r\nATENCAO: codigo duplicado no cadastro.":"")+
     "\r\n\r\nFonte colaborativa; confirme no rotulo fisico antes de corrigir. Nenhum dado alterado.",
     "Confrontamento de produto",MessageBoxButtons.OK,same&&duplicates<=1?MessageBoxIcon.Information:MessageBoxIcon.Warning);
   }catch(Exception ex){
    if(!IsDisposed)MessageBox.Show(prefix+"Consulta online indisponivel: "+ex.Message+"\r\nNenhum dado alterado.","Confrontamento de produto");
   }finally{if(!IsDisposed)trigger.Enabled=true;}
  }
  async System.Threading.Tasks.Task ConsultBarcode(Button trigger){
   using(var dialog=new StyledDialogForm {Text="Consulta de código de barras",Width=650,Height=270,MinimumSize=new Size(600,240),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var label=new Label {Text="Digite ou leia o código de barras:",Dock=DockStyle.Top,Height=34,Font=new Font("Segoe UI",10,FontStyle.Bold)};
    var code=new TextBox {Dock=DockStyle.Top,Font=new Font("Segoe UI",12)};
    var confirm=new Button {Text="Consultar",Dock=DockStyle.Bottom,Height=42,DialogResult=DialogResult.OK};
    dialog.Controls.Add(confirm);dialog.Controls.Add(code);dialog.Controls.Add(label);
    dialog.AcceptButton=confirm;
    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
    string barcode=code.Text.Trim();
    if(!System.Text.RegularExpressions.Regex.IsMatch(barcode,@"^\d{8,14}$")){MessageBox.Show("Código de barras inválido. Informe 8 a 14 dígitos.");return;}
    try{
     string local=LookupLocalProductName(barcode);
     if(!string.IsNullOrWhiteSpace(local)){MessageBox.Show(local+"\nFonte: banco local. Nenhum dado alterado.","Produto encontrado");return;}
     if(MessageBox.Show("Código não encontrado no catálogo local.\nDeseja pesquisar na internet?","Pesquisa opcional",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
     trigger.Enabled=false;
     string result=await System.Threading.Tasks.Task.Run(()=>LookupBarcodeName(barcode));
     MessageBox.Show(string.IsNullOrWhiteSpace(result)?"Produto não encontrado na base pública.":result+"\nFonte: consulta online. Nenhum dado alterado.","Resultado da consulta");
    }catch(Exception ex){MessageBox.Show("Não foi possível consultar a internet. O programa continua disponível offline.\n"+ex.Message,"Consulta");}
    finally{trigger.Enabled=true;}
   }
  }
  string LookupLocalProductName(string barcode){
   using(var connection=Open())
   using(var cmd=new SQLiteCommand("SELECT name FROM products WHERE TRIM(COALESCE(barcode,''))=@barcode AND COALESCE(deleted,0)=0 LIMIT 1",connection)){
    cmd.Parameters.AddWithValue("@barcode",barcode.Trim());
    var result=cmd.ExecuteScalar();
    return result==null||result==DBNull.Value?null:Convert.ToString(result);
   }
  }
  static bool ValidBarcodeCheckDigit(string barcode){
   if(barcode.Length!=12&&barcode.Length!=13&&barcode.Length!=14)return true;
   int sum=0;
   for(int i=barcode.Length-2,weight=3;i>=0;i--,weight=weight==3?1:3)sum+=(barcode[i]-'0')*weight;
   return (10-(sum%10))%10==barcode[barcode.Length-1]-'0';
  }
  sealed class BarcodeProductData {public string Name,Brand,Category;}
  static string JsonProductField(string json,string key){
   string pattern="\\\""+System.Text.RegularExpressions.Regex.Escape(key)+"\\\"\\s*:\\s*\\\"([^\\\"]*)\\\"";
   var match=System.Text.RegularExpressions.Regex.Match(json,pattern);
   return match.Success?System.Text.RegularExpressions.Regex.Unescape(match.Groups[1].Value).Trim():"";
  }
  sealed class ProductLookupWebClient:System.Net.WebClient{
   protected override System.Net.WebRequest GetWebRequest(Uri address){
    var request=base.GetWebRequest(address);
    request.Timeout=8000;
    return request;
   }
  }
  static string CatalogCachePath{get{return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArmazemGratidaoNovo","catalogo-produtos-offline.db");}}
  static BarcodeProductData CachedBarcode(string code){
   if(!System.IO.File.Exists(CatalogCachePath))return null;
   using(var c=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=CatalogCachePath,ReadOnly=true,FailIfMissing=true}.ToString())){
    c.Open();
    using(var cmd=new SQLiteCommand("SELECT name,brand,category FROM catalog WHERE barcode=@barcode LIMIT 1",c)){
     cmd.Parameters.AddWithValue("@barcode",code);
     using(var reader=cmd.ExecuteReader())if(reader.Read())return new BarcodeProductData{Name=Convert.ToString(reader[0]),Brand=Convert.ToString(reader[1]),Category=Convert.ToString(reader[2])};
    }
   }
   return null;
  }
  static void RememberBarcode(string code,BarcodeProductData product){
   if(product==null||string.IsNullOrWhiteSpace(product.Name))return;
   System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(CatalogCachePath));
   using(var c=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=CatalogCachePath}.ToString())){
    c.Open();
    using(var create=new SQLiteCommand("CREATE TABLE IF NOT EXISTS catalog(barcode TEXT PRIMARY KEY,name TEXT NOT NULL,brand TEXT,category TEXT,updated_at TEXT)",c))create.ExecuteNonQuery();
    using(var insert=new SQLiteCommand("INSERT OR REPLACE INTO catalog(barcode,name,brand,category,updated_at) VALUES(@code,@name,@brand,@category,datetime('now'))",c)){
     insert.Parameters.AddWithValue("@code",code);insert.Parameters.AddWithValue("@name",product.Name);
     insert.Parameters.AddWithValue("@brand",product.Brand??"");insert.Parameters.AddWithValue("@category",product.Category??"");insert.ExecuteNonQuery();
    }
   }
  }
  static BarcodeProductData LookupBarcodeProduct(string barcode){
   try{var cached=CachedBarcode(barcode);if(cached!=null)return cached;}catch{}
   System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
   string url="https://world.openfoodfacts.org/api/v2/product/"+barcode+".json?fields=product_name_pt,product_name,brands,categories,status";
   using(var client=new ProductLookupWebClient()){
    client.Encoding=System.Text.Encoding.UTF8;
    client.Headers[System.Net.HttpRequestHeader.UserAgent]="ArmazemGratidao/1.0 (barcode product lookup)";
    string json;
    try{json=client.DownloadString(url);}
    catch(System.Net.WebException ex){
     var response=ex.Response as System.Net.HttpWebResponse;
     if(response!=null&&response.StatusCode==System.Net.HttpStatusCode.NotFound)
      return null; // Código não encontrado no catálogo; não é falha do cadastro.
     throw;
    }
    if(!System.Text.RegularExpressions.Regex.IsMatch(json,"\\\"status\\\"\\s*:\\s*1(?:\\D|$)"))return null;
    string name=JsonProductField(json,"product_name_pt");
    if(string.IsNullOrWhiteSpace(name))name=JsonProductField(json,"product_name");
    if(string.IsNullOrWhiteSpace(name))return null;
    string brand=JsonProductField(json,"brands");
    string category=JsonProductField(json,"categories");
    if(brand.Contains(","))brand=brand.Split(',')[0].Trim();
    if(category.Contains(","))category=category.Split(',')[0].Trim();
    name=System.Text.RegularExpressions.Regex.Replace(name,@"\s+"," ").Trim();
    brand=System.Text.RegularExpressions.Regex.Replace(brand,@"\s+"," ").Trim();
    category=System.Text.RegularExpressions.Regex.Replace(category,@"\s+"," ").Trim();
    var found=new BarcodeProductData {Name=name,Brand=brand,Category=category};
    try{RememberBarcode(barcode,found);}catch{} // Consulta online nunca falha por problema no cache.
    return found;
   }
  }
  static string LookupBarcodeName(string barcode){
   System.Net.ServicePointManager.SecurityProtocol|=System.Net.SecurityProtocolType.Tls12;
   string url="https://world.openfoodfacts.org/api/v2/product/"+barcode+".json?fields=product_name_pt,product_name";
   using(var client=new System.Net.WebClient()){
    client.Encoding=System.Text.Encoding.UTF8;
    client.Headers[System.Net.HttpRequestHeader.UserAgent]="ArmazemGratidao/1.0 (product lookup)";
    string json=client.DownloadString(url);
    foreach(string key in new[]{"product_name_pt","product_name"}){
     var match=System.Text.RegularExpressions.Regex.Match(json, "\\\"" + key + "\\\"\\s*:\\s*\\\"([^\\\"]+)\\\"");
     if(match.Success){
      string name=System.Text.RegularExpressions.Regex.Unescape(match.Groups[1].Value).Trim();
      if(name.Length>0)return name;
     }
    }
   }
   return null;
  }
  public void OpenNewProduct(string initialInput){
   InsertProduct(initialInput);
  }
  // Campo simples, sem setas nem zeros monetários automáticos. Cultura explícita.
  sealed class ProductEntryNumber:TextBox{
   static readonly System.Globalization.CultureInfo Br=System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
   readonly bool money;
   readonly decimal maximum;
   int digits;
   decimal current;
   bool formatting;
   public event EventHandler ValueChanged;
   public ProductEntryNumber(bool currency,int precision,decimal max,bool startBlank){
    money=currency;digits=precision;maximum=max;TextAlign=HorizontalAlignment.Right;MaxLength=24;
    if(!startBlank)Text=FormatValue(0m);
   }
   public decimal Maximum{get{return maximum;}}
   public decimal Minimum{get{return 0m;}}
   public decimal Value{
    get{return current;}
    set{
     if(value<0||value>maximum||Math.Round(value,digits)!=value)throw new ArgumentOutOfRangeException("value");
     SetValue(value);
     SetText(FormatValue(value));
    }
   }
   string FormatValue(decimal value){return value.ToString((money?"C":"N")+digits,Br);}
   void SetText(string text){formatting=true;try{Text=text;}finally{formatting=false;}}
   void SetValue(decimal value){
    if(current==value)return;
    current=value;
    var handler=ValueChanged;if(handler!=null)handler(this,EventArgs.Empty);
   }
   bool TryRead(out decimal value){
    value=0m;
    string input=Text.Trim();
    if(money&&input.StartsWith("R$",StringComparison.Ordinal))input=input.Substring(2).Trim();
    if(input.Length==0)return false;
    // Aceitar vírgula decimal e agrupamento brasileiro; ponto decimal simples também.
    string pattern=digits==0?@"^\d+$":@"^\d+(,\d{1,"+digits+@"})?$";
    string grouped=digits==0?@"^\d{1,3}(\.\d{3})+$":@"^\d{1,3}(\.\d{3})+(,\d{1,"+digits+@"})?$";
    if(System.Text.RegularExpressions.Regex.IsMatch(input,pattern)||System.Text.RegularExpressions.Regex.IsMatch(input,grouped)){
     if(!decimal.TryParse(input,System.Globalization.NumberStyles.AllowDecimalPoint|System.Globalization.NumberStyles.AllowThousands,Br,out value))return false;
    }else if(digits>0&&System.Text.RegularExpressions.Regex.IsMatch(input,@"^\d+\.\d{1,"+digits+@"}$")){
     if(!decimal.TryParse(input,System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out value))return false;
    }else return false;
    return value>=0&&value<=maximum&&Math.Round(value,digits)==value;
   }
   public bool CommitInput(bool required){
    if(string.IsNullOrWhiteSpace(Text)){
     if(required)return false;
     SetValue(0m);if(!money)SetText(FormatValue(0m));return true;
    }
    decimal parsed;if(!TryRead(out parsed))return false;
    SetValue(parsed);SetText(FormatValue(parsed));return true;
   }
   public bool SetPrecision(int precision){
    if(!CommitInput(false)||Math.Round(current,precision)!=current)return false;
    digits=precision;SetText(FormatValue(current));return true;
   }
   protected override void OnTextChanged(EventArgs e){
    base.OnTextChanged(e);
    if(formatting)return;
    decimal parsed;if(TryRead(out parsed))SetValue(parsed);
    else if(string.IsNullOrWhiteSpace(Text))SetValue(0m);
   }
   protected override void OnEnter(EventArgs e){base.OnEnter(e);if(money&&Text.TrimStart().StartsWith("R$",StringComparison.Ordinal))SetText(current.ToString("F"+digits,Br));SelectAll();}
   protected override void OnLeave(EventArgs e){CommitInput(false);base.OnLeave(e);}
  }
  // EAN-13 de circulação restrita (prefixo 20), exclusivo para uso interno.
  string GenerateInternalBarcode(){
   using(var c=Open())
   using(var check=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE TRIM(COALESCE(barcode,''))=@code",c)){
    var p=check.Parameters.AddWithValue("@code","");
    using(var rng=System.Security.Cryptography.RandomNumberGenerator.Create()){
     byte[] bytes=new byte[8];
     for(int attempt=0;attempt<1000;attempt++){
      rng.GetBytes(bytes);
      string body="20"+(BitConverter.ToUInt64(bytes,0)%10000000000UL).ToString("D10",System.Globalization.CultureInfo.InvariantCulture);
      int sum=0;
      for(int i=0;i<12;i++)sum+=(body[i]-'0')*(i%2==0?1:3);
      string code=body+((10-sum%10)%10).ToString(System.Globalization.CultureInfo.InvariantCulture);
      p.Value=code;
      if(Convert.ToInt64(check.ExecuteScalar())==0)return code;
     }
    }
   }
   throw new Exception("Não foi possível gerar um código livre. Tente novamente.");
  }
  static void RegisterInitialQuantity(SQLiteConnection c,SQLiteTransaction tx,long id,decimal quantity){
   using(var q=new SQLiteCommand("CREATE TABLE IF NOT EXISTS product_quantity_movements (id INTEGER PRIMARY KEY AUTOINCREMENT,product_id INTEGER NOT NULL,movement_at TEXT NOT NULL,quantity_before NUMERIC NOT NULL,quantity_added NUMERIC NOT NULL,quantity_after NUMERIC NOT NULL,reason TEXT NOT NULL)",c,tx))q.ExecuteNonQuery();
   int oldAuth;string oldOperation;
   using(var q=new SQLiteCommand("SELECT authorized,operation FROM runtime_operation_context WHERE id=1",c,tx))
   using(var rd=q.ExecuteReader()){
    if(!rd.Read())throw new Exception("Proteção de estoque não encontrada.");
    oldAuth=Convert.ToInt32(rd[0]);oldOperation=Convert.ToString(rd[1]);
   }
   using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=1,operation='ENTRADA_QTD_AUDITADA' WHERE id=1",c,tx))
    if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao autorizar estoque inicial.");
   using(var q=new SQLiteCommand("UPDATE products SET stock=@quantity WHERE id=@id",c,tx)){
    q.Parameters.AddWithValue("@quantity",quantity);q.Parameters.AddWithValue("@id",id);
    if(q.ExecuteNonQuery()!=1)throw new Exception("Estoque inicial não atualizado.");
   }
   using(var q=new SQLiteCommand("INSERT INTO product_quantity_movements(product_id,movement_at,quantity_before,quantity_added,quantity_after,reason) VALUES(@id,@time,0,@quantity,@quantity,'Estoque inicial pelo cadastro')",c,tx)){
    q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@time",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));q.Parameters.AddWithValue("@quantity",quantity);
    if(q.ExecuteNonQuery()!=1)throw new Exception("Movimentação inicial não registrada.");
   }
   using(var q=new SQLiteCommand("INSERT INTO stock_audit_log(product_id,product_name,barcode,event_type,quantity_before,quantity_after,quantity_delta,reference_type,reason) SELECT id,name,COALESCE(barcode,''),'ENTRADA_QTD',0,@quantity,@quantity,'ESTOQUE','Estoque inicial pelo cadastro' FROM products WHERE id=@id",c,tx)){
    q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@quantity",quantity);
    if(q.ExecuteNonQuery()!=1)throw new Exception("Falha na auditoria do estoque inicial.");
   }
   using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=@auth,operation=@operation WHERE id=1",c,tx)){
    q.Parameters.AddWithValue("@auth",oldAuth);q.Parameters.AddWithValue("@operation",oldOperation);
    if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao restaurar proteção de estoque.");
   }
  }
  void InsertProduct(string initialInput=""){
   using(var form=new StyledDialogForm {Text="Cadastrar Produto",Width=940,Height=720,MinimumSize=new Size(760,570),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.Sizable,MaximizeBox=true,AutoScroll=true}){
    var panel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=14,Padding=new Padding(16,12,16,12),Margin=Padding.Empty,AutoScroll=true};
    panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,170));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    var barcode=new TextBox{Name="amzgInsertBarcode"};var ownCode=new CheckBox {Text="Não pesquisar este código na internet (opcional)",AutoSize=true};var name=new TextBox {Name="amzgInsertName",Multiline=false,Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top};var brand=new TextBox();var category=new TextBox();
    string initial=(initialInput??"").Trim();
    if(System.Text.RegularExpressions.Regex.IsMatch(initial,@"^\d{1,64}$"))barcode.Text=initial;
    else name.Text=initial;
    HashSet<string> availableColumns;
    using(var checkConnection=Open())availableColumns=ProductColumns(checkConnection);
    brand.Enabled=availableColumns.Contains("brand");
    category.Enabled=availableColumns.Contains("category");
    var expiry=new DateTimePicker {Format=DateTimePickerFormat.Short,ShowCheckBox=true,Checked=false};
    var byWeight=new CheckBox {Text="Vendido por peso (kg)",AutoSize=true};
    expiry.Enabled=availableColumns.Contains("expiry_date")||availableColumns.Contains("expiration_date")||availableColumns.Contains("validade");
    byWeight.Enabled=availableColumns.Contains("sold_by_weight")||availableColumns.Contains("is_weighted")||availableColumns.Contains("por_peso");
    var price=new ProductEntryNumber(true,2,1000000m,true){Name="amzgInsertPrice",Width=170};
    var cost=new ProductEntryNumber(true,2,1000000m,true){Name="amzgInsertCost",Width=170};
    var stock=new ProductEntryNumber(false,0,10000000m,false){Name="amzgInsertStock",Width=170};
    byWeight.Name="amzgInsertByWeight";
    byWeight.CheckedChanged+=(sender,args)=>{
     if(!stock.SetPrecision(byWeight.Checked?3:0)){
      if(!byWeight.Checked){MessageBox.Show("A quantidade fracionada precisa permanecer no modo peso (kg).");byWeight.Checked=true;}
      else{MessageBox.Show("Corrija a quantidade antes de mudar o tipo de venda.");}
     }
    };
    
    // A disposicao final e montada em secoes, preservando os mesmos controles e eventos.
    // Nao adicionar os campos a linhas antigas: seriam sobrepostos aos botoes.
    Control[] fields={barcode,name,stock,cost,price,brand,category,expiry,byWeight};
    foreach(Control field in fields)field.Margin=new Padding(3,4,6,4);
       // Descrição: comprimento horizontal até o limite da coluna; altura normal de um campo.
       
       barcode.Width=230;barcode.Anchor=AnchorStyles.Left|AnchorStyles.Top;barcode.MaxLength=64;brand.Width=220;brand.Anchor=AnchorStyles.Left|AnchorStyles.Top;category.Width=220;category.Anchor=AnchorStyles.Left|AnchorStyles.Top;name.Multiline=false;name.AutoSize=true;name.Dock=DockStyle.None;name.Width=520;name.Anchor=AnchorStyles.Left|AnchorStyles.Top;
    // Porcentagem de ganho calculada sobre o custo, sem nova coluna no banco.
    var gainPercent=new NumericUpDown{Name="amzgInsertGainPercent",DecimalPlaces=2,Minimum=-100,Maximum=100000,Increment=1,Width=110};
    var gainValue=new Label{AutoSize=true,Font=new Font("Segoe UI",10,FontStyle.Bold),ForeColor=Color.FromArgb(20,73,158),Padding=new Padding(6,7,0,0)};
    // Campos proporcionais e sem barra de rolagem horizontal.
    var pricingRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=1,Margin=Padding.Empty,Padding=Padding.Empty,AutoScroll=false};
    pricingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
    pricingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,88));
    pricingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,92));
    pricingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,92));
    pricingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    pricingRow.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
    price.Dock=DockStyle.Fill;price.Margin=new Padding(0,2,5,2);
    gainPercent.Dock=DockStyle.Fill;gainPercent.Margin=new Padding(0,2,5,2);
    gainValue.Dock=DockStyle.Fill;gainValue.AutoSize=false;gainValue.TextAlign=ContentAlignment.MiddleLeft;
    pricingRow.Controls.Add(price,0,0);
    pricingRow.Controls.Add(new Label{Text="Ganho %",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter},1,0);
    pricingRow.Controls.Add(gainPercent,2,0);
    var applyGain=new Button{Name="amzgApplyGain",Text="Aplicar %",Dock=DockStyle.Fill,TabIndex=2};
    pricingRow.Controls.Add(applyGain,3,0);
    pricingRow.Controls.Add(gainValue,4,0);
    // O bloco de preco sera colocado na secao de dados abaixo.
    // Campo Preco fica em painel aninhado: TabIndex explicito evita pulo para Marca.
    barcode.TabIndex=0;name.TabIndex=1;stock.TabIndex=2;cost.TabIndex=3;
    pricingRow.TabIndex=4;price.TabIndex=0;gainPercent.TabIndex=1;
    brand.TabIndex=5;category.TabIndex=6;expiry.TabIndex=7;byWeight.TabIndex=8;
    // Percentual desejado é independente do preço manual. Somente Aplicar % altera o preço.
    Action updateGain=()=>{
     decimal gain=price.Value-cost.Value;
     decimal percentage=cost.Value>0?gain*100m/cost.Value:0m;
     gainValue.Text="Ganho: "+gain.ToString("C2",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))+" ("+percentage.ToString("N2")+"%)";
    };
    cost.ValueChanged+=(sender,args)=>updateGain();
    price.ValueChanged+=(sender,args)=>updateGain();
    applyGain.Click+=(sender,args)=>{
     if(!cost.CommitInput(true)){MessageBox.Show("Informe um custo válido em reais.");cost.Focus();return;}
     if(cost.Value<=0){MessageBox.Show("Informe o custo antes de aplicar o percentual.");return;}
     decimal calculated=Math.Round(cost.Value*(1m+gainPercent.Value/100m),2,MidpointRounding.AwayFromZero);
     if(calculated<price.Minimum||calculated>price.Maximum){MessageBox.Show("Preço calculado fora do limite.");return;}
     price.Value=calculated;
     updateGain();
    };
    updateGain();
    // Codigo proprio fica na secao de pesquisa, sem ocupar linha de formulario.
    var lookup=new Button {Text="Buscar dados do código",Width=190,Height=32};
    var lookupStatus=new Label {Text="Aceita código original ou próprio. A pesquisa online é opcional para códigos comerciais.",AutoSize=false,Dock=DockStyle.Fill,Margin=new Padding(3,3,3,3),ForeColor=Color.FromArgb(20,73,158)};
    bool lookingUp=false;
    string lastLookupCode="";
    int lookupGeneration=0;
    Func<System.Threading.Tasks.Task> fetchProduct=async ()=>{
     string code=barcode.Text.Trim();
     if(lookingUp)return;
     if(code==lastLookupCode&&!string.IsNullOrWhiteSpace(name.Text))return;
     if(ownCode.Checked){lookupStatus.Text="Código interno próprio: consulta online desativada.";return;}
     if(!System.Text.RegularExpressions.Regex.IsMatch(code,@"^\d{8,14}$")){lookupStatus.Text="Código próprio aceito; consulta online disponível para códigos numéricos de 8 a 14 dígitos.";return;}
     int thisLookup=++lookupGeneration;
     string initialName=name.Text,initialBrand=brand.Text,initialCategory=category.Text;
     lookingUp=true;lookup.Enabled=false;lookup.Text="Pesquisando...";lookupStatus.Text="Consultando catálogo local e base pública...";
     try{
      string localName=LookupLocalProductName(code);
      if(!string.IsNullOrWhiteSpace(localName)){
       lookupStatus.Text="Já cadastrado: "+localName+" — não é permitido duplicar.";
       MessageBox.Show("Este código já pertence ao produto: "+localName+"\nO cadastro existente não será alterado.","Produto existente");
       lastLookupCode=code;return;
      }
      var data=await System.Threading.Tasks.Task.Run(()=>LookupBarcodeProduct(code));
      if(barcode.IsDisposed||form.IsDisposed||thisLookup!=lookupGeneration||barcode.Text.Trim()!=code){if(!lookupStatus.IsDisposed)lookupStatus.Text="Código alterado durante a pesquisa. Pesquise novamente.";return;}
      if(data==null||string.IsNullOrWhiteSpace(data.Name)){
       lookupStatus.Text="Produto não encontrado. Complete o cadastro manualmente.";
       lastLookupCode=code;return;
      }
      bool editedDuringLookup=name.Text!=initialName||brand.Text!=initialBrand||category.Text!=initialCategory;
      if(editedDuringLookup){lookupStatus.Text="Campos alterados durante a pesquisa. Dados digitados preservados; pesquise novamente se desejar.";lastLookupCode=code;return;}
      bool hasManualText=!string.IsNullOrWhiteSpace(name.Text)||!string.IsNullOrWhiteSpace(brand.Text)||!string.IsNullOrWhiteSpace(category.Text);
      if(hasManualText&&MessageBox.Show("Dados encontrados na internet para "+code+".\nSubstituir os campos de descrição, marca e categoria já preenchidos?","Confirmar preenchimento",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes){
       lookupStatus.Text="Dados existentes mantidos.";lastLookupCode=code;return;
      }
      if(data.Name.Length>250){lookupStatus.Text="Descrição muito longa na base pública. Revise antes de salvar.";data.Name=data.Name.Substring(0,250).Trim();}
      name.Text=data.Name;
      if(brand.Enabled&&!string.IsNullOrWhiteSpace(data.Brand))brand.Text=data.Brand.Length>120?data.Brand.Substring(0,120).Trim():data.Brand;
      if(category.Enabled&&!string.IsNullOrWhiteSpace(data.Category))category.Text=data.Category.Length>120?data.Category.Substring(0,120).Trim():data.Category;
      lookupStatus.Text="Preenchido pela base pública. Confira os dados e informe preço, custo e estoque antes de salvar.";
      lastLookupCode=code;
     }catch(Exception ex){lastLookupCode="";lookupStatus.Text="Falha na consulta online. Confira a conexão e clique em Buscar dados do código para tentar novamente.";MessageBox.Show("Não foi possível consultar o catálogo online.\n\nDetalhes: "+ex.Message+"\n\nO cadastro manual permanece disponível e nenhum produto foi alterado.","Busca de produto");}
     finally{lookingUp=false;if(!lookup.IsDisposed){lookup.Enabled=true;lookup.Text="Buscar dados do código";if(!form.IsDisposed&&barcode.Text.Trim()!=code)lookupStatus.Text="Código alterado. Pressione Enter para pesquisar o novo código.";}}
    };
    barcode.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;name.Focus();}};
    // Tab nativo usa TabIndex. Enter avanca para o campo seguinte na mesma ordem.
    name.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;stock.Focus();}};
    stock.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;cost.Focus();}};
    cost.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;price.Focus();}};
    price.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;gainPercent.Focus();}};
    barcode.Leave+=async (s,e)=>{if(!ownCode.Checked&&System.Text.RegularExpressions.Regex.IsMatch(barcode.Text.Trim(),@"^\d{8,14}$"))await fetchProduct();};
    barcode.TextChanged+=(s,e)=>{lookupGeneration++;if(barcode.Text.Trim()!=lastLookupCode)lookupStatus.Text="Pressione Enter para consultar o código.";};
    barcode.MaxLength=64;
    barcode.ShortcutsEnabled=true;
    barcode.CharacterCasing=CharacterCasing.Normal;
    lookup.Click+=async (s,e)=>{lastLookupCode="";await fetchProduct();};
    ownCode.CheckedChanged+=(s,e)=>{lookup.Enabled=!ownCode.Checked;lookupStatus.Text=ownCode.Checked?"Código salvo sem consulta online.":"Consulta online opcional para códigos comerciais.";};
    // Acoes antigas restauradas, com funcoes reais e sem cobrir os campos.
    var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=false,WrapContents=true,Margin=new Padding(3,2,3,2)};
    lookup.Text="Procurar";lookup.Width=110;
    var verify=new Button{Text="Verificar",Width=110,Height=32};
    verify.Click+=(sender,args)=>{
     string code=barcode.Text.Trim();
     if(code.Length==0){lookupStatus.Text="Informe um codigo para verificar.";barcode.Focus();return;}
     string existing=LookupLocalProductName(code);
     if(!string.IsNullOrWhiteSpace(existing)){lookupStatus.Text="Codigo ja cadastrado: "+existing;return;}
     if(System.Text.RegularExpressions.Regex.IsMatch(code,@"^\d{12,14}$")&&!ValidBarcodeCheckDigit(code)){
      lookupStatus.Text="Atencao: digito verificador do codigo nao confere.";return;
     }
     lookupStatus.Text="Codigo sem duplicidade local. Confira descricao, custo e preco antes de cadastrar.";
    };
    var refresh=new Button{Text="Atualizar dados",Width=135,Height=32};
    refresh.Click+=async (sender,args)=>{lastLookupCode="";await fetchProduct();};
    actions.Controls.Add(lookup);actions.Controls.Add(verify);actions.Controls.Add(refresh);
    var researchAtRegistration=new Button{Text="Central de pesquisa (3 bases)",Width=270,Height=36};
    researchAtRegistration.Click+=(sender,args)=>OpenBarcodeResearchCenter(barcode.Text.Trim(),name.Text.Trim());
    var fiscalAtRegistration=new Button{Text="Pesquisa fiscal / NCM",Width=245,Height=36};
    fiscalAtRegistration.Click+=(sender,args)=>OpenFiscalResearchCenter(barcode.Text.Trim(),name.Text.Trim());
    // Linhas com largura definida para os campos curtos; descricao ocupa o espaco restante.
    var productFieldsGrid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=6,Padding=new Padding(12,8,12,8),BackColor=Color.FromArgb(241,247,254)};
    productFieldsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,180));
    productFieldsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
    productFieldsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,170));
    productFieldsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
    for(int i=0;i<6;i++)productFieldsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
    Action<string,Control,int,int> put=(caption,field,row,col)=>{
     var lbl=new Label{Text=caption,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",10,FontStyle.Bold)};
     productFieldsGrid.Controls.Add(lbl,col,row);productFieldsGrid.Controls.Add(field,col+1,row);
    };
    var generateCode=new Button{Name="amzgGenerateBarcode",Text="Gerar código de barras",Width=195,Height=32,Anchor=AnchorStyles.Left,TabStop=false};
    generateCode.Click+=(sender,args)=>{
     if(barcode.Text.Trim().Length>0&&MessageBox.Show("Substituir o código informado por um código próprio?","Gerar código",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
     try{
      string generated=GenerateInternalBarcode();
      ownCode.Checked=true;barcode.Text=generated;
      lookupStatus.Text="Código próprio gerado; não é um GTIN comercial.";
      name.Focus();
     }catch(Exception ex){MessageBox.Show(ex.Message,"Código não gerado");}
    };
    put("Código de barras",barcode,0,0);
    productFieldsGrid.Controls.Add(generateCode,2,0);productFieldsGrid.SetColumnSpan(generateCode,2);
    put("Descrição do produto",name,1,0);productFieldsGrid.SetColumnSpan(name,3);
    put("Quantidade inicial",stock,2,0);put("Custo do produto (R$)",cost,2,2);
    put("Preço de venda (R$)",pricingRow,3,0);productFieldsGrid.SetColumnSpan(pricingRow,3);
    put("Marca",brand,4,0);put("Categoria",category,4,2);
    put("Validade",expiry,5,0);put("Tipo de venda",byWeight,5,2);
    barcode.Width=230;barcode.Dock=DockStyle.None;name.Dock=DockStyle.Fill;name.Width=520;
    stock.Width=145;cost.Width=145;brand.Width=220;category.Width=220;expiry.Width=180;
    var research=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(12,5,12,5),BackColor=Color.FromArgb(241,247,254)};
    research.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    research.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
    research.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
    research.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    actions.Dock=DockStyle.Fill;actions.WrapContents=false;
    lookup.Width=130;verify.Width=130;refresh.Width=160;
    research.Controls.Add(actions,0,0);
    var secondary=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
    secondary.Controls.Add(researchAtRegistration);secondary.Controls.Add(fiscalAtRegistration);
    research.Controls.Add(secondary,0,1);
    var researchBottom=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true};
    ownCode.AutoSize=true;researchBottom.Controls.Add(ownCode);
    lookupStatus.AutoSize=false;lookupStatus.Width=550;lookupStatus.Height=44;
    researchBottom.Controls.Add(lookupStatus);research.Controls.Add(researchBottom,0,2);
    // Os grupos ficam em linhas proprias; a rolagem vertical e interna.
    panel.ColumnCount=1;panel.ColumnStyles.Clear();panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    panel.RowCount=5;panel.RowStyles.Clear();
    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,275));
    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,145));
    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,8));
    panel.Controls.Add(new Label{Text="DADOS DO PRODUTO",Dock=DockStyle.Fill,ForeColor=Color.FromArgb(190,30,48),Font=new Font("Segoe UI",12,FontStyle.Bold)},0,0);
    panel.Controls.Add(productFieldsGrid,0,1);
    panel.Controls.Add(new Label{Text="PESQUISA E CONFERÊNCIA",Dock=DockStyle.Fill,ForeColor=Color.FromArgb(190,30,48),Font=new Font("Segoe UI",12,FontStyle.Bold)},0,2);
    panel.Controls.Add(research,0,3);

    var save=new Button {Text="Cadastrar Produto",Width=166,Height=34,BackColor=Color.FromArgb(24,84,170),ForeColor=Color.White};
    save.Click+=(s,e)=>{
     barcode.Text=barcode.Text.Trim();
     if(barcode.Text.Length==0){MessageBox.Show("Informe o código de barras original ou um código próprio.");return;}
     if(barcode.Text.Any(char.IsWhiteSpace)||barcode.Text.Any(char.IsControl)){MessageBox.Show("O código não pode conter espaços ou caracteres de controle.");barcode.Focus();return;}
     if(!ownCode.Checked&&!string.IsNullOrWhiteSpace(barcode.Text)&&barcode.Text.Length>=12&&!ValidBarcodeCheckDigit(barcode.Text)){if(MessageBox.Show("O dígito verificador do código de barras não confere. Deseja revisar o código antes de salvar?","Conferir código",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes){barcode.Focus();return;}}
     if(string.IsNullOrWhiteSpace(name.Text)){MessageBox.Show("Informe a descrição.");return;}
     try{
      if(!stock.CommitInput(true)){MessageBox.Show("Informe uma quantidade válida (unidades inteiras ou peso em kg).");stock.Focus();return;}
      if(!cost.CommitInput(true)){MessageBox.Show("Informe o custo em reais, inclusive zero se for o caso.");cost.Focus();return;}
      if(!price.CommitInput(true)){MessageBox.Show("Informe o preço de venda em reais.");price.Focus();return;}
      decimal salePrice=Math.Round(price.Value,2,MidpointRounding.AwayFromZero);
      decimal unitCost=Math.Round(cost.Value,2,MidpointRounding.AwayFromZero);
      decimal initialStock=Math.Round(stock.Value,3,MidpointRounding.AwayFromZero);
      using(var c=Open(false)){
       var cols=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
       using(var cmd=new SQLiteCommand("PRAGMA table_info(products)",c))using(var reader=cmd.ExecuteReader())while(reader.Read())cols.Add(Convert.ToString(reader["name"]));
       foreach(var field in new[]{"barcode","name","price","cost","stock"})if(!cols.Contains(field))throw new Exception("Campo necessário ausente: products."+field);
       using(var check=new SQLiteCommand("SELECT COUNT(*) FROM products WHERE TRIM(COALESCE(barcode,''))=@code AND @code<>''",c)){
        check.Parameters.AddWithValue("@code",barcode.Text.Trim());
        if(Convert.ToInt64(check.ExecuteScalar())>0)throw new Exception("Código de barras já cadastrado.");
       }
       // Uma cópia SQLite é criada antes de qualquer alteração.
       string backup=db+".antes-produto-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
       using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=backup}.ToString())){
        copy.Open();c.BackupDatabase(copy,"main","main",-1,null,0);
       }
       string expiryCol=cols.Contains("expiry_date")?"expiry_date":cols.Contains("expiration_date")?"expiration_date":cols.Contains("validade")?"validade":null;
       string weightCol=cols.Contains("sold_by_weight")?"sold_by_weight":cols.Contains("is_weighted")?"is_weighted":cols.Contains("por_peso")?"por_peso":null;
       string extraCols=(cols.Contains("brand")?",brand":"")+(cols.Contains("category")?",category":"")+(expiryCol!=null?",\""+expiryCol+"\"":"")+(weightCol!=null?",\""+weightCol+"\"":"");
       string extraParams=(cols.Contains("brand")?",@brand":"")+(cols.Contains("category")?",@category":"")+(expiryCol!=null?",@expiry":"")+(weightCol!=null?",@weight":"");
       using(var tx=c.BeginTransaction())using(var cmd=new SQLiteCommand("INSERT INTO products(barcode,name,price,cost,stock"+extraCols+") VALUES(@barcode,@name,@price,@cost,@stock"+extraParams+")",c,tx)){
        cmd.Parameters.AddWithValue("@barcode",barcode.Text.Trim());cmd.Parameters.AddWithValue("@name",name.Text.Trim());cmd.Parameters.AddWithValue("@price",salePrice);cmd.Parameters.AddWithValue("@cost",unitCost);cmd.Parameters.AddWithValue("@stock",0M);
        if(cols.Contains("brand"))cmd.Parameters.AddWithValue("@brand",brand.Text.Trim());
        if(cols.Contains("category"))cmd.Parameters.AddWithValue("@category",category.Text.Trim());
        if(expiryCol!=null)cmd.Parameters.AddWithValue("@expiry",expiry.Checked?(object)expiry.Value.ToString("yyyy-MM-dd"):DBNull.Value);
        if(weightCol!=null)cmd.Parameters.AddWithValue("@weight",byWeight.Checked?1:0);
        if(cmd.ExecuteNonQuery()!=1)throw new Exception("Produto não inserido.");
        long newId=c.LastInsertRowId;
        if(initialStock>0)RegisterInitialQuantity(c,tx,newId,initialStock);
        using(var persisted=new SQLiteCommand("SELECT price,cost,stock FROM products WHERE id=@id",c,tx)){
         persisted.Parameters.AddWithValue("@id",newId);
         using(var rd=persisted.ExecuteReader()){
          if(!rd.Read()||Convert.ToDecimal(rd[0])!=salePrice||Convert.ToDecimal(rd[1])!=unitCost||Convert.ToDecimal(rd[2])!=initialStock)
           throw new Exception("Os valores gravados divergem do cadastro; nenhuma alteração foi confirmada.");
         }
        }
        tx.Commit();
       }
      }
      form.DialogResult=DialogResult.OK;form.Close();
     }catch(Exception ex){MessageBox.Show(ex.Message,"Produto não salvo");}
    };
    StyleDialog(form,panel);
    AttachProductCalculator(form,panel,cost,price);
    AttachRealPricing(form,cost,price);
    // O rodape e FIXO na janela. Antes ficava depois da calculadora
    // dentro da area rolavel e o botao Salvar desaparecia abaixo da tela.
    save.Width=270;save.Height=42;save.BackColor=Color.FromArgb(190,30,48);
    save.Name="amzgInsertSave";
    var footer=new FlowLayoutPanel{Name="amzgInsertFixedFooter",Dock=DockStyle.Bottom,
     Height=64,Padding=new Padding(12,8,16,8),FlowDirection=FlowDirection.RightToLeft,
     WrapContents=false,BackColor=Color.FromArgb(229,242,255)};
    var cancel=new Button{Text="Cancelar",Name="amzgInsertCancel",Width=125,Height=42,CausesValidation=false};
    cancel.Click+=(sender,args)=>form.Close();
    footer.Controls.Add(cancel);footer.Controls.Add(save);
    form.Controls.Add(footer);
    footer.BringToFront();
    form.Shown+=(s,e)=>{
     // Nao iniciar a janela no meio do formulario: a barra superior deve ficar visivel.
     cost.Text="";price.Text="";stock.Value=0m;
     panel.AutoScrollPosition=new Point(0,0);
     barcode.Focus();
     panel.AutoScrollPosition=new Point(0,0);
    };
    if(form.ShowDialog(this)==DialogResult.OK)LoadProducts();
   }
  }
 }
}
