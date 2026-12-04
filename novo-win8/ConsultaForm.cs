using System;
using System.Data;
using System.Data.SQLite;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows.Forms;
namespace ArmazemGratidao {
 public sealed class ConsultaForm:StyledDialogForm {
  readonly string db;readonly bool credit;
  public bool IsCreditWindow {get{return credit;}}
bool previous=false;bool selectedDate=false;bool selectedMonth=false;
  readonly DateTimePicker dateFilter=new DateTimePicker {Format=DateTimePickerFormat.Short,Width=115};
  readonly DateTimePicker monthFilter=new DateTimePicker {Format=DateTimePickerFormat.Custom,CustomFormat="MMMM yyyy",ShowUpDown=true,Width=175};
  readonly TextBox saleSearch=new TextBox {Width=110};
  readonly Label summary=new Label {Dock=DockStyle.Bottom,Height=36,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",10,FontStyle.Bold),BackColor=Color.FromArgb(229,242,255)};
  readonly DataGridView master=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
  readonly DataGridView details=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
  bool loadingMaster=false;
  readonly Label heading=new Label {Dock=DockStyle.Top,Height=46,Font=new Font("Segoe UI",13,FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft};
  // Componentes do painel de vendas. O modulo Fiado mantem seu layout anterior.
  readonly DateTimePicker rangeEnd=new DateTimePicker{Format=DateTimePickerFormat.Short,Width=120};
  readonly ComboBox customerFilter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,
   Font=new Font("Segoe UI",9f),Width=170};
  readonly Label saleInfo=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,
   ForeColor=Color.FromArgb(27,55,102),Font=new Font("Segoe UI",10f,FontStyle.Bold)};
  readonly Label saleTotal=new Label{Dock=DockStyle.Right,Width=186,
   Font=new Font("Segoe UI",16f,FontStyle.Bold),ForeColor=Color.FromArgb(182,29,49),
   TextAlign=ContentAlignment.MiddleCenter};
  readonly Label footerCount=new Label(),footerToday=new Label(),footerMonth=new Label();
  readonly Label headerToday=new Label(),headerMonth=new Label();
  readonly Label headerDayCaption=new Label();
  bool selectedRange=false;bool customerOptionsLoading=false;
  string chosenCustomer="";
  readonly Color salesBlue=Color.FromArgb(18,70,153);
  readonly Color salesLight=Color.FromArgb(242,247,253);
  long? detailSaleId;long detailItemId;Form detailOwner;bool detailOpen;
  const string BulkCheckColumn="amzgSaleChecked";
  bool changingChecks=false,bulkDateOpen=false;
  Label bulkSelectionCount;Button bulkDateButton,bulkSelectAll,bulkClear;

  // Estilo nativo, leve e compacto: preserva as funcoes dos controles.
  static void SalesRound(Control control,int radius){
   Action apply=()=>{
    if(control.IsDisposed||control.Width<radius*2+4||control.Height<radius*2+4)return;
    using(var shape=new GraphicsPath()){
     int w=control.Width-1,h=control.Height-1,d=radius*2;
     shape.AddArc(0,0,d,d,180,90);shape.AddArc(w-d,0,d,d,270,90);
     shape.AddArc(w-d,h-d,d,d,0,90);shape.AddArc(0,h-d,d,d,90,90);
     shape.CloseFigure();
     Region former=control.Region;control.Region=new Region(shape);
     if(former!=null)former.Dispose();
    }
   };
   control.Resize+=(sender,args)=>apply();apply();
  }
  // Icones desenhados com GDI+: funcionam no Windows 8 sem fontes especiais.
  static Image SalesActionIcon(string key,int size=26){
   var image=new Bitmap(size,size);
   using(var g=Graphics.FromImage(image)){
    g.SmoothingMode=SmoothingMode.AntiAlias;
    g.Clear(Color.Transparent);
    g.ScaleTransform(size/28f,size/28f);
    using(var p=new Pen(Color.White,2.5f))
    using(var f=new SolidBrush(Color.White)){
     p.StartCap=p.EndCap=System.Drawing.Drawing2D.LineCap.Round;
     string k=key.ToLowerInvariant();
     if(k.Contains("new")||k.Contains("nova")){
      g.DrawEllipse(p,4,4,20,20);g.DrawLine(p,14,9,14,19);g.DrawLine(p,9,14,19,14);
     }else if(k.Contains("today")||k.Contains("previous")){
      g.DrawRectangle(p,5,7,18,16);
      g.DrawLine(p,5,12,23,12);g.DrawLine(p,10,4,10,9);g.DrawLine(p,18,4,18,9);
      if(k.Contains("previous")){g.DrawArc(p,10,13,9,8,30,260);}
     }else if(k.Contains("edit")){
      g.DrawLine(p,7,20,18,9);g.DrawLine(p,11,23,22,12);
      g.DrawLine(p,19,7,24,12);g.DrawLine(p,5,24,11,23);
     }else if(k.Contains("delete")){
      g.DrawRectangle(p,9,9,11,15);g.DrawLine(p,6,7,22,7);
      g.DrawLine(p,11,4,17,4);g.DrawLine(p,13,13,13,21);g.DrawLine(p,16,13,16,21);
     }else if(k.Contains("report")||k.Contains("daily")){
      g.DrawLine(p,4,24,24,24);g.FillRectangle(f,6,14,4,10);
      g.FillRectangle(f,12,9,4,15);g.FillRectangle(f,18,5,4,19);
     }else if(k.Contains("search")){
      g.DrawEllipse(p,5,5,14,14);g.DrawLine(p,18,18,25,25);
     }else{
      g.DrawArc(p,4,4,20,20,45,275);
      g.DrawLine(p,19,4,24,10);g.DrawLine(p,24,10,15,11);
     }
    }
   }
   return image;
  }
  static Image SalesCartIcon(){
   var image=new Bitmap(64,64);
   using(var g=Graphics.FromImage(image)){
    g.SmoothingMode=SmoothingMode.AntiAlias;
    g.Clear(Color.Transparent);
    using(var pen=new Pen(Color.White,4f))
    using(var white=new SolidBrush(Color.White)){
     pen.StartCap=pen.EndCap=LineCap.Round;
     pen.LineJoin=LineJoin.Round;
     g.DrawLine(pen,7,10,16,10);g.DrawLine(pen,16,10,23,43);
     g.DrawLine(pen,23,43,52,43);
     g.DrawLine(pen,18,18,57,18);g.DrawLine(pen,57,18,51,35);
     g.DrawLine(pen,51,35,22,35);g.DrawLine(pen,22,35,18,18);
     g.FillEllipse(white,25,48,8,8);g.FillEllipse(white,46,48,8,8);
    }
   }
   return image;
  }

  static Button SalesButton(string name,string caption,Color back){
   string text=caption.Contains("  ")?caption.Substring(caption.IndexOf("  ")+2):caption;
   var btn=new Button{Name=name,Text=text,Dock=DockStyle.Fill,
    Image=SalesActionIcon(name),ImageAlign=ContentAlignment.MiddleLeft,
    TextImageRelation=TextImageRelation.ImageBeforeText,
    Margin=new Padding(3,8,3,8),Padding=new Padding(4,1,4,1),
    FlatStyle=FlatStyle.Flat,BackColor=back,ForeColor=Color.White,
    Cursor=Cursors.Hand,UseMnemonic=false,AutoEllipsis=true,
    TextAlign=ContentAlignment.MiddleCenter,
    Font=new Font("Segoe UI",9.1f,FontStyle.Bold)};
   btn.FlatAppearance.BorderSize=0;
   btn.FlatAppearance.MouseOverBackColor=ControlPaint.Light(back,0.17f);
   btn.Disposed+=(sender,args)=>{if(btn.Image!=null){btn.Image.Dispose();btn.Image=null;}};
   SalesRound(btn,10);
   return btn;
  }
  static Label SalesText(string title,Font font,Color color){
   return new Label{Text=title,Font=font,ForeColor=color,
    Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,AutoEllipsis=true};
  }
  void StyleSalesGrid(DataGridView table){
   table.Font=new Font("Segoe UI",9.2f,FontStyle.Regular);
   table.BackgroundColor=Color.White;
   table.BorderStyle=BorderStyle.None;
   table.RowHeadersVisible=false;
   table.ReadOnly=true;
   table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
   table.MultiSelect=false;
   table.ScrollBars=ScrollBars.Both;
   table.AllowUserToResizeRows=false;
   table.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;
   table.RowTemplate.Height=33;
   table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
   table.ColumnHeadersHeight=38;
   table.ColumnHeadersVisible=true;
   table.EnableHeadersVisualStyles=false;
   table.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(17,71,153);
   table.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
   table.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);
   table.DefaultCellStyle.ForeColor=Color.FromArgb(31,53,90);
   table.DefaultCellStyle.SelectionBackColor=Color.FromArgb(48,117,209);
   table.DefaultCellStyle.SelectionForeColor=Color.White;
   table.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(241,246,252);
   table.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
   table.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
  }
  void BuildSalesPage(){
   BackColor=Color.FromArgb(246,249,253);
   StyleSalesGrid(master);
   StyleSalesGrid(details);
   details.CellFormatting+=(sender,args)=>{
    if(args.RowIndex<0||args.ColumnIndex<0||args.Value==null)return;
    var column=details.Columns[args.ColumnIndex];
    if(column.Name!="quantidade")return;
    decimal quantity;
    if(decimal.TryParse(Convert.ToString(args.Value),out quantity)){
     args.Value=quantity==decimal.Truncate(quantity)?
      quantity.ToString("N0"):quantity.ToString("N3");
     args.FormattingApplied=true;
    }
   };
   var layout=new TableLayoutPanel{Name="amzgSalesLayout",Dock=DockStyle.Fill,
    ColumnCount=1,RowCount=5,Padding=new Padding(9,0,9,9),Margin=Padding.Empty};
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,64f));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48f));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,51f));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100f));
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,52f));

   var banner=new Panel{Name="amzgSalesBanner",Dock=DockStyle.Fill,Margin=Padding.Empty,
    BackColor=Color.FromArgb(11,47,107)};
   banner.Paint+=(sender,args)=>{
    using(var gradient=new LinearGradientBrush(banner.ClientRectangle,
     Color.FromArgb(11,44,104),Color.FromArgb(17,76,161),0f))
     args.Graphics.FillRectangle(gradient,banner.ClientRectangle);
   };
   var bannerColumns=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
   bannerColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,64));
   bannerColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,70));
   bannerColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
   var emblem=new PictureBox{Dock=DockStyle.Fill,Margin=new Padding(8),Image=SalesCartIcon(),SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.Transparent};
   emblem.Disposed+=(sender,args)=>{if(emblem.Image!=null)emblem.Image.Dispose();};
   bannerColumns.Controls.Add(emblem,0,0);
   var brand=new Label{Name="amzgSalesBrand",Text="ARMAZÉM GRATIDÃO",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",21f,FontStyle.Bold),ForeColor=Color.White,AutoEllipsis=true};
   bannerColumns.Controls.Add(brand,1,0);
   var module=new Label{Name="amzgSalesModuleTitle",Text="VENDAS",Dock=DockStyle.Fill,Margin=new Padding(8,9,12,9),TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",19f,FontStyle.Bold),BackColor=Color.FromArgb(190,16,30),ForeColor=Color.White};
   SalesRound(module,10);bannerColumns.Controls.Add(module,2,0);
   banner.Controls.Add(bannerColumns);
   layout.Controls.Add(banner,0,0);

   var navigation=new TableLayoutPanel{Name="amzgSalesNavigation",
    Dock=DockStyle.Fill,ColumnCount=7,RowCount=1,
    Margin=Padding.Empty,Padding=Padding.Empty};
   foreach(float width in new float[]{19f,13f,14f,15f,14f,12f,13f})
    navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
   var backSlot=new Panel{Name="amzgSalesBackSlot",Dock=DockStyle.Fill,
    Margin=new Padding(3,8,3,8)};
   navigation.Controls.Add(backSlot,0,0);
   var newSale=SalesButton("amzgSalesNewSale","⊕  Nova Venda",salesBlue);
   newSale.Click+=(sender,args)=>{
    var main=Application.OpenForms.OfType<MainForm>().FirstOrDefault();
    if(main!=null)main.OpenPdvFromModule();
    else MessageBox.Show("Abra o PDV pelo menu principal.","Vendas");
   };
   var today=SalesButton("amzgSalesToday","▣  Vendas do Dia",salesBlue);
   today.Click+=(sender,args)=>{previous=false;selectedDate=false;selectedMonth=false;selectedRange=false;LoadMaster();};
   var older=SalesButton("amzgSalesPrevious","▣  Vendas Anteriores",salesBlue);
   older.Click+=(sender,args)=>{previous=true;selectedDate=false;selectedMonth=false;selectedRange=false;LoadMaster();};
   var edit=SalesButton("amzgSalesEdit","✎  Editar Venda",salesBlue);
   edit.Click+=(sender,args)=>ShowSaleItems();
   var remove=SalesButton("amzgSalesDelete","▤  Excluir Venda",salesBlue);
   remove.Click+=(sender,args)=>DeleteSale();
   var reports=SalesButton("amzgSalesReports","▥  Totais / Relatórios",salesBlue);
   var reportMenu=new ContextMenuStrip();
   reportMenu.Items.Add("Totais por dia",null,(sender,args)=>ShowDailyTotals());
   reportMenu.Items.Add("Metas de vendas e projeção mensal",null,(sender,args)=>ShowSalesGoals());
   reportMenu.Items.Add("Ver apenas a data inicial",null,(sender,args)=>{
    selectedDate=true;selectedMonth=false;selectedRange=false;previous=false;LoadMaster();});
   reportMenu.Items.Add("Ver mês selecionado",null,(sender,args)=>{
    selectedMonth=true;selectedDate=false;selectedRange=false;previous=false;LoadMaster();});
   reportMenu.Items.Add("Mês anterior",null,(sender,args)=>{
    monthFilter.Value=monthFilter.Value.AddMonths(-1);
    selectedMonth=true;selectedDate=false;selectedRange=false;previous=false;LoadMaster();});
   reportMenu.Items.Add("Próximo mês",null,(sender,args)=>{
    monthFilter.Value=monthFilter.Value.AddMonths(1);
    selectedMonth=true;selectedDate=false;selectedRange=false;previous=false;LoadMaster();});
   reports.Click+=(sender,args)=>reportMenu.Show(reports,new Point(0,reports.Height));
   foreach(var btn in new[]{newSale,today,older,edit,remove,reports})
    navigation.Controls.Add(btn,navigation.Controls.Count,0);
   FormClosed+=(sender,args)=>reportMenu.Dispose();
   layout.Controls.Add(navigation,0,1);
   // Em telas estreitas (Windows 8 / 1024 px), duas fileiras evitam
   // cortar os nomes dos botoes. Em telas largas continua uma fila.
   bool narrowNav=false;
   Action fitNavigation=()=>{
    if(navigation.IsDisposed)return;
    bool twoRows=layout.ClientSize.Width<1000;
    if(twoRows==narrowNav&&navigation.Controls.Count==7)return;
    narrowNav=twoRows;
    Control[] actions=navigation.Controls.Cast<Control>().ToArray();
    navigation.SuspendLayout();
    try{
     navigation.Controls.Clear();
     navigation.ColumnStyles.Clear();navigation.RowStyles.Clear();
     navigation.ColumnCount=twoRows?4:7;navigation.RowCount=twoRows?2:1;
     if(twoRows){
      for(int i=0;i<4;i++)navigation.ColumnStyles.Add(
       new ColumnStyle(SizeType.Percent,25f));
      navigation.RowStyles.Add(new RowStyle(SizeType.Percent,50f));
      navigation.RowStyles.Add(new RowStyle(SizeType.Percent,50f));
     }else{
      foreach(float weight in new float[]{19f,13f,14f,15f,14f,12f,13f})
       navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,weight));
      navigation.RowStyles.Add(new RowStyle(SizeType.Percent,100f));
     }
     for(int i=0;i<actions.Length;i++){
      int col=twoRows?i%4:i,row=twoRows?i/4:0;
      navigation.Controls.Add(actions[i],col,row);
     }
     layout.RowStyles[1].Height=twoRows?82f:48f;
    }finally{navigation.ResumeLayout(true);}
   };
   layout.SizeChanged+=(sender,args)=>fitNavigation();
   fitNavigation();

   var filters=new TableLayoutPanel{Name="amzgSalesFilters",Dock=DockStyle.Fill,
    ColumnCount=11,RowCount=1,Padding=new Padding(9,6,9,6),
    Margin=new Padding(1,0,1,4),BackColor=Color.FromArgb(233,241,252)};
   float[] widths={6f,4f,12f,4f,12f,6f,13f,10f,8f,12f,13f};
   foreach(float w in widths)filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,w));
   filters.Controls.Add(SalesText("Período:",new Font("Segoe UI",9,FontStyle.Bold),Color.FromArgb(25,52,92)),0,0);
   filters.Controls.Add(SalesText("De:",new Font("Segoe UI",9,FontStyle.Bold),Color.FromArgb(25,52,92)),1,0);
   dateFilter.Format=DateTimePickerFormat.Custom;dateFilter.CustomFormat="dd/MM/yyyy";
   dateFilter.Dock=DockStyle.Fill;dateFilter.Margin=new Padding(1,4,2,4);
   dateFilter.Value=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);
   filters.Controls.Add(dateFilter,2,0);
   filters.Controls.Add(SalesText("Até:",new Font("Segoe UI",9,FontStyle.Bold),Color.FromArgb(25,52,92)),3,0);
   rangeEnd.Format=DateTimePickerFormat.Custom;rangeEnd.CustomFormat="dd/MM/yyyy";
   rangeEnd.Dock=DockStyle.Fill;rangeEnd.Margin=new Padding(1,4,2,4);
   rangeEnd.Value=DateTime.Today;
   filters.Controls.Add(rangeEnd,4,0);
   filters.Controls.Add(SalesText("Cliente:",new Font("Segoe UI",9,FontStyle.Bold),Color.FromArgb(25,52,92)),5,0);
   customerFilter.Dock=DockStyle.Fill;customerFilter.Margin=new Padding(1,4,2,4);
   filters.Controls.Add(customerFilter,6,0);
   filters.Controls.Add(SalesText("Nº da Venda:",new Font("Segoe UI",8.6f,FontStyle.Bold),Color.FromArgb(25,52,92)),7,0);
   saleSearch.Dock=DockStyle.Fill;saleSearch.Margin=new Padding(1,4,2,4);
   filters.Controls.Add(saleSearch,8,0);
   var search=SalesButton("amzgSalesSearch","⌕  Pesquisar",salesBlue);
   var update=SalesButton("amzgSalesUpdate","↻  Atualizar",Color.FromArgb(56,110,188));
   search.Margin=new Padding(2,2,2,2);
   update.Margin=new Padding(2,2,2,2);
   search.Click+=(sender,args)=>{
    if(saleSearch.Text.Trim().Length>0)SearchSale();
    else if(dateFilter.Value.Date>rangeEnd.Value.Date)
     MessageBox.Show("A data inicial não pode ser posterior à data final.","Vendas");
    else {selectedRange=true;selectedMonth=false;selectedDate=false;previous=false;LoadMaster();}
   };
   update.Click+=(sender,args)=>{if(saleSearch.Text.Trim().Length>0)SearchSale();else LoadMaster();};
   saleSearch.KeyDown+=(sender,args)=>{if(args.KeyCode==Keys.Enter){search.PerformClick();args.SuppressKeyPress=true;}};
   // Em Vendas Anteriores, escolher uma data mostra as vendas daquele dia.
   dateFilter.ValueChanged+=(sender,args)=>{
    if((previous||selectedDate)&&!loadingMaster){
     selectedDate=true;selectedMonth=false;selectedRange=false;previous=false;
     rangeEnd.Value=dateFilter.Value.Date;LoadMaster();
    }
   };
   customerFilter.SelectedIndexChanged+=(sender,args)=>{
    if(customerOptionsLoading)return;
    chosenCustomer=customerFilter.SelectedIndex<=0?"":Convert.ToString(customerFilter.SelectedItem);
    LoadMaster();
   };
   filters.Controls.Add(search,9,0);filters.Controls.Add(update,10,0);
   SalesRound(filters,12);
   layout.Controls.Add(filters,0,2);

   var left=new Panel{Name="amzgSalesListPanel",Dock=DockStyle.Fill,Margin=new Padding(0,5,0,4),BackColor=Color.White,Padding=new Padding(2)};
   var leftHeader=new Label{Name="amzgSalesListTitle",Dock=DockStyle.Top,Height=35,BackColor=Color.FromArgb(7,43,98),ForeColor=Color.White,Font=new Font("Segoe UI",12f,FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft,Text="  LISTA DE VENDAS"};
   var instruction=new Label{Name="amzgSalesDoubleClickHint",Dock=DockStyle.Bottom,Height=30,Text="Duplo clique em qualquer venda para abrir os detalhes.",TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",9f,FontStyle.Bold),ForeColor=Color.FromArgb(22,58,121),BackColor=Color.FromArgb(225,238,253)};
   var batchBar=new TableLayoutPanel{Name="amzgSalesBatchBar",Dock=DockStyle.Top,Height=39,ColumnCount=4,RowCount=1,Padding=new Padding(3),BackColor=Color.FromArgb(232,241,253)};
   foreach(float w in new float[]{22,22,22,34})batchBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,w));
   batchBar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   bulkSelectAll=SalesButton("amzgSalesSelectAll","Marcar todas",salesBlue);
   bulkClear=SalesButton("amzgSalesClearSelection","Desmarcar todas",salesBlue);
   bulkDateButton=SalesButton("amzgSalesBatchDate","Alterar data / hora das marcadas",Color.FromArgb(185,30,45));
   bulkSelectionCount=new Label{Name="amzgSalesBatchCount",Text="0 selecionadas",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.FromArgb(16,49,106),Font=new Font("Segoe UI",9f,FontStyle.Bold)};
   foreach(var b in new[]{bulkSelectAll,bulkClear,bulkDateButton})b.Margin=new Padding(2,1,2,1);
   bulkSelectAll.Click+=(sender,args)=>SetAllSaleChecks(true);
   bulkClear.Click+=(sender,args)=>SetAllSaleChecks(false);
   bulkDateButton.Click+=(sender,args)=>EditCheckedSaleDates();
   batchBar.Controls.Add(bulkSelectAll,0,0);batchBar.Controls.Add(bulkClear,1,0);batchBar.Controls.Add(bulkSelectionCount,2,0);batchBar.Controls.Add(bulkDateButton,3,0);
   master.CurrentCellDirtyStateChanged+=(sender,args)=>{
    if(master.IsCurrentCellDirty&&master.CurrentCell!=null&&master.CurrentCell.OwningColumn.Name==BulkCheckColumn)
     master.CommitEdit(DataGridViewDataErrorContexts.Commit);
   };
   master.CellValueChanged+=(sender,args)=>{
    if(!loadingMaster&&!changingChecks&&args.RowIndex>=0&&args.ColumnIndex>=0&&master.Columns[args.ColumnIndex].Name==BulkCheckColumn)RefreshBulkSelection();
   };
   left.Controls.Add(master);left.Controls.Add(instruction);left.Controls.Add(batchBar);left.Controls.Add(leftHeader);
   SalesRound(left,10);layout.Controls.Add(left,0,3);
   var bottom=new TableLayoutPanel{Name="amzgSalesTotalsBar",Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,3,0,0),Padding=new Padding(10,3,10,3),BackColor=Color.FromArgb(7,43,98)};
   bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
   foreach(var label in new[]{footerToday,footerMonth}){
    label.Dock=DockStyle.Fill;label.TextAlign=ContentAlignment.MiddleCenter;label.ForeColor=Color.FromArgb(255,226,84);label.Font=new Font("Segoe UI",13f,FontStyle.Bold);label.AutoEllipsis=true;
   }
   bottom.Controls.Add(footerToday,0,0);bottom.Controls.Add(footerMonth,1,0);
   SalesRound(bottom,10);layout.Controls.Add(bottom,0,4);
   Controls.Add(layout);
   LoadCustomerOptions();
  }

  void LoadCustomerOptions(){
   if(credit)return;
   customerOptionsLoading=true;
   try{
    customerFilter.Items.Clear();
    customerFilter.Items.Add("Todos os Clientes");
    var customers=Query("SELECT DISTINCT TRIM(customer_name) AS nome FROM sales "+
     "WHERE TRIM(COALESCE(customer_name,''))<>'' ORDER BY nome COLLATE NOCASE LIMIT 2000");
    foreach(DataRow row in customers.Rows){
     var name=Convert.ToString(row["nome"]);
     if(!string.IsNullOrWhiteSpace(name))customerFilter.Items.Add(name);
    }
    customerFilter.SelectedIndex=0;
   }catch(Exception){customerFilter.Items.Clear();customerFilter.Items.Add("Todos os Clientes");customerFilter.SelectedIndex=0;}
   finally{customerOptionsLoading=false;}
  }

  public ConsultaForm(string path,bool fiado){
   db=path;credit=fiado;
   Text=fiado?"Fiado - Clientes e Vendas":"Vendas - Itens por Venda";
   Width=1360;Height=850;MinimumSize=new Size(1020,660);
   Font=new Font("Segoe UI",9.5f);
   BackColor=Color.FromArgb(246,249,253);
   var working=Screen.FromControl(this).WorkingArea;
   Size=new Size(Math.Min(Width,working.Width),Math.Min(Height,working.Height));
   if(!fiado){StartPosition=FormStartPosition.CenterScreen;WindowState=FormWindowState.Maximized;}
   if(fiado){
    // Nao alterar o modulo Fiado por causa do novo visual de Vendas.
    var split=new SplitContainer{Dock=DockStyle.Fill,
     Orientation=Orientation.Horizontal,SplitterDistance=465};
    split.Panel1.Controls.Add(master);
    split.Panel2.Controls.Add(details);
    Controls.Add(split);Controls.Add(heading);
    heading.Text="FIADO | Selecione um cliente";
    foreach(var table in new[]{master,details}){
     table.Font=new Font("Segoe UI",10f);
     table.BackgroundColor=Color.White;
     table.RowHeadersVisible=false;
     table.EnableHeadersVisualStyles=false;
     table.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(22,75,160);
     table.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
    }
   }else BuildSalesPage();
   master.SelectionChanged+=(sender,args)=>{if(!loadingMaster&&credit)LoadDetails();};
   master.CellDoubleClick+=(sender,args)=>{
    if(args.RowIndex<0||loadingMaster||credit||detailOpen||bulkDateOpen||(args.ColumnIndex>=0&&master.Columns[args.ColumnIndex].Name==BulkCheckColumn))return;
    master.CurrentCell=master.Rows[args.RowIndex].Cells["cliente"];ShowSaleItems();
   };
   Activated+=(sender,args)=>{if(!credit&&!loadingMaster&&!detailOpen&&!bulkDateOpen&&CheckedSaleRows().Length==0)LoadMaster();};
   LoadMaster();
  }

  // Atualiza somente a lista de vendas aberta após uma venda ser gravada.
  public void RefreshAfterRecordedSale(){
   if(IsDisposed||credit)return;
   if(InvokeRequired){BeginInvoke(new Action(RefreshAfterRecordedSale));return;}
   LoadMaster();
  }
  DataTable Query(string sql,string param=null,object value=null) {
   var dt=new DataTable();
   using(var c=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=db,ReadOnly=true,FailIfMissing=true}.ToString())) {
    c.Open();using(var cmd=new SQLiteCommand(sql,c)) {
     if(param!=null)cmd.Parameters.AddWithValue(param,value??DBNull.Value);
     using(var a=new SQLiteDataAdapter(cmd))a.Fill(dt);
    }
   }return dt;
  }
  // Total por data calculado em todas as vendas do banco, sem limite de linhas visíveis.
  // Uma venda corrigida de data é refletida automaticamente no dia de destino.
  static string SalesWithDailyTotalsSql(){
   return "SELECT s.id AS venda,s.created_at AS data,s.customer_name AS cliente,"+
    "s.payment_method AS pagamento,s.gross_total AS total,"+
    "(SELECT COUNT(*) FROM sale_items si WHERE si.sale_id=s.id) AS itens,"+
    "COALESCE(day.total,0) AS 'Total do dia' "+
    "FROM sales s LEFT JOIN (SELECT date(created_at) AS dia,SUM(COALESCE(gross_total,0)) AS total "+
    "FROM sales GROUP BY date(created_at)) day ON day.dia=date(s.created_at)";
  }
  void ShowSalesGoals(){
   if(credit)return;
   try{
    using(var dialog=new StyledDialogForm{Text="Metas de vendas | acompanhamento diario e mensal",
     Width=1120,Height=740,MinimumSize=new Size(780,540),StartPosition=FormStartPosition.CenterParent,
     BackColor=Color.FromArgb(238,245,253)}){
     var top=new FlowLayoutPanel{Dock=DockStyle.Top,Height=92,Padding=new Padding(12,10,8,6),WrapContents=true,AutoScroll=true,BackColor=Color.White};
     var month=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="MMMM yyyy",ShowUpDown=true,Width=185};
     var target=new NumericUpDown{DecimalPlaces=2,Maximum=100000000,ThousandsSeparator=true,Width=170};
     var save=new Button{Text="Salvar meta mensal",Width=160,Height=34};
     var refresh=new Button{Text="Atualizar resultados",Width=165,Height=34};
     top.Controls.Add(new Label{Text="Mes:",AutoSize=true,Padding=new Padding(0,8,0,0)});
     top.Controls.Add(month);
     top.Controls.Add(new Label{Text="Meta de vendas R$:",AutoSize=true,Padding=new Padding(8,8,0,0)});
     top.Controls.Add(target);top.Controls.Add(save);top.Controls.Add(refresh);
     var dashboard=new TableLayoutPanel{Dock=DockStyle.Top,Height=230,ColumnCount=4,RowCount=2,
      Padding=new Padding(12,10,12,8),BackColor=Color.FromArgb(238,245,253)};
     for(int i=0;i<4;i++)dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25f));
     for(int i=0;i<2;i++)dashboard.RowStyles.Add(new RowStyle(SizeType.Percent,50f));
     var cards=new Label[8];
     string[] captions={"META MENSAL","VENDIDO NO MES","ATINGIDO","FALTA PARA META",
      "META DIARIA","ESPERADO ATE HOJE","MEDIA NECESSARIA / DIA","PROJECAO DO MES"};
     for(int i=0;i<cards.Length;i++){
      var card=new Label{Dock=DockStyle.Fill,Margin=new Padding(5),Padding=new Padding(12,10,6,6),
       BackColor=Color.White,ForeColor=Color.FromArgb(22,75,160),
       Font=new Font("Segoe UI",11,FontStyle.Bold),AutoEllipsis=false,
       Text=captions[i]+Environment.NewLine+"R$ 0,00"};
      cards[i]=card;dashboard.Controls.Add(card,i%4,i/4);
     }
     var detail=new Label{Dock=DockStyle.Top,Height=50,Padding=new Padding(14,6,10,4),
      BackColor=Color.FromArgb(226,237,251),Font=new Font("Segoe UI",9.5f,FontStyle.Regular),
      ForeColor=Color.FromArgb(35,66,105),AutoEllipsis=false};
     var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
      RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
      BackgroundColor=Color.White,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
      ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize};
     Action load=()=>{
      var first=new DateTime(month.Value.Year,month.Value.Month,1);
      int days=DateTime.DaysInMonth(first.Year,first.Month);
      string key=first.ToString("yyyy-MM");
      decimal goal=0m;
      var byDay=new System.Collections.Generic.Dictionary<int,decimal>();
      using(var cn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db}.ToString())){
       cn.Open();
       using(var cmd=new SQLiteCommand(@"CREATE TABLE IF NOT EXISTS monthly_sales_goals(
        month_key TEXT PRIMARY KEY,goal_amount NUMERIC NOT NULL DEFAULT 0,
        updated_at TEXT NOT NULL DEFAULT (datetime('now','localtime')))",cn))cmd.ExecuteNonQuery();
       using(var cmd=new SQLiteCommand("SELECT goal_amount FROM monthly_sales_goals WHERE month_key=@month",cn)){
        cmd.Parameters.AddWithValue("@month",key);
        object value=cmd.ExecuteScalar();if(value!=null&&value!=DBNull.Value)goal=Convert.ToDecimal(value);
       }
       using(var cmd=new SQLiteCommand(@"SELECT CAST(strftime('%d',created_at) AS INTEGER),SUM(COALESCE(gross_total,0))
        FROM sales WHERE created_at>=@first AND created_at<@next
        AND UPPER(COALESCE(status,'')) NOT LIKE '%EXCLUID%'
        GROUP BY date(created_at)",cn)){
        cmd.Parameters.AddWithValue("@first",first.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("@next",first.AddMonths(1).ToString("yyyy-MM-dd"));
        using(var rd=cmd.ExecuteReader())while(rd.Read())
         byDay[Convert.ToInt32(rd[0])]=rd[1]==DBNull.Value?0m:Convert.ToDecimal(rd[1]);
       }
      }
      target.Value=Math.Max(target.Minimum,Math.Min(target.Maximum,goal));
      decimal dailyGoal=days>0?Math.Round(goal/days,2):0m;
      var now=DateTime.Today;
      int elapsed=first.Year==now.Year&&first.Month==now.Month?now.Day:
       first.AddMonths(1)<=now?days:0;
      decimal accumulated=0m,actual=0m;
      var table=new DataTable();
      table.Columns.Add("Data",typeof(string));
      table.Columns.Add("Meta diaria (R$)",typeof(decimal));
      table.Columns.Add("Vendido (R$)",typeof(decimal));
      table.Columns.Add("Falta no dia (R$)",typeof(decimal));
      table.Columns.Add("Atingido no dia (%)",typeof(decimal));
      table.Columns.Add("Acumulado (R$)",typeof(decimal));
      table.Columns.Add("Meta acumulada (R$)",typeof(decimal));
      table.Columns.Add("Falta no mes (R$)",typeof(decimal));
      for(int day=1;day<=days;day++){
       decimal sold;byDay.TryGetValue(day,out sold);
       actual+=sold;
       decimal planned=day==days?goal-dailyGoal*(days-1):dailyGoal;
       accumulated+=planned;
       table.Rows.Add(first.AddDays(day-1).ToString("dd/MM/yyyy"),planned,sold,
        Math.Max(0m,planned-sold),planned>0?Math.Round(sold/planned*100m,1):0m,
        actual,accumulated,Math.Max(0m,goal-actual));
      }
      grid.DataSource=table;
      foreach(DataGridViewColumn col in grid.Columns)if(col.Name!="Data")col.DefaultCellStyle.Format="N2";
      decimal soldMonth=byDay.Values.Sum();
      decimal expected=days>0?goal*elapsed/days:0m;
      decimal projection=elapsed>0?Math.Round(soldMonth/elapsed*days,2):0m;
      decimal remaining=Math.Max(0m,goal-soldMonth);
      decimal required=days>elapsed?Math.Round(remaining/(days-elapsed),2):remaining;
      string[] values={goal.ToString("N2"),soldMonth.ToString("N2"),
       (goal>0?Math.Round(soldMonth/goal*100m,1):0m).ToString("N1")+"%",
       remaining.ToString("N2"),dailyGoal.ToString("N2"),expected.ToString("N2"),
       required.ToString("N2"),projection.ToString("N2")};
      for(int i=0;i<cards.Length;i++)
       cards[i].Text=captions[i]+Environment.NewLine+(i==2?"":"R$ ")+values[i];
      detail.Text="Diferenca para o esperado: R$ "+(soldMonth-expected).ToString("N2")+
       "  |  Base: vendas registradas, excluindo vendas removidas. Projecao pelos dias corridos.";
     };
     save.Click+=(sender,args)=>{
      try{
       using(var cn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db}.ToString())){
        cn.Open();
        using(var cmd=new SQLiteCommand(@"INSERT OR REPLACE INTO monthly_sales_goals(month_key,goal_amount,updated_at)
         VALUES(@month,@goal,datetime('now','localtime'))",cn)){
         cmd.Parameters.AddWithValue("@month",month.Value.ToString("yyyy-MM"));
         cmd.Parameters.AddWithValue("@goal",target.Value);cmd.ExecuteNonQuery();
        }
       }
       load();
      }catch(Exception ex){MessageBox.Show("Meta nao salva: "+ex.Message,"Metas");}
     };
     refresh.Click+=(sender,args)=>load();
     month.ValueChanged+=(sender,args)=>load();
     dialog.Controls.Add(grid);dialog.Controls.Add(detail);dialog.Controls.Add(dashboard);dialog.Controls.Add(top);
     load();dialog.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Nao foi possivel abrir as metas: "+ex.Message,"Metas",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }

  void ShowDailyTotals(){
   if(credit)return;
   try{
    string condition=SalesFilterSql();
    var days=QueryFiltered("SELECT date(created_at) AS 'Data',COUNT(*) AS 'Vendas',"+
     "ROUND(SUM(COALESCE(gross_total,0)),2) AS 'Total vendido (R$)' FROM sales WHERE "+condition+
     " GROUP BY date(created_at) ORDER BY date(created_at) DESC");
    using(var dialog=new StyledDialogForm{Text="Fechamento de vendas - totais diários",Width=680,Height=520,StartPosition=FormStartPosition.CenterParent,BackColor=Color.FromArgb(229,242,255)}){
     decimal total=0;long count=0;
     foreach(DataRow row in days.Rows){total+=Convert.ToDecimal(row["Total vendido (R$)"]);count+=Convert.ToInt64(row["Vendas"]);}
     var header=new Label{Dock=DockStyle.Top,Height=72,Padding=new Padding(12),Font=new Font("Segoe UI",11,FontStyle.Bold),
      Text="Dias: "+days.Rows.Count+"  |  Vendas: "+count+"  |  Total vendido: R$ "+total.ToString("N2")+
      Environment.NewLine+"Valores por data de realização (não por horário de consulta)."};
     var table=new DataGridView{Dock=DockStyle.Fill,DataSource=days,ReadOnly=true,AllowUserToAddRows=false,
      RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,BackgroundColor=Color.White};
     if(table.Columns.Contains("Total vendido (R$)"))table.Columns["Total vendido (R$)"].DefaultCellStyle.Format="N2";
     dialog.Controls.Add(table);dialog.Controls.Add(header);dialog.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível calcular os totais diários: "+ex.Message,"Vendas",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  string SalesFilterSql(){
   string condition;
   if(selectedRange)condition="created_at >= @start AND created_at < date(@end,'+1 day')";
   else if(selectedMonth)condition="created_at >= @date AND created_at < date(@date,'+1 month')";
   else if(selectedDate)condition="created_at >= @date AND created_at < date(@date,'+1 day')";
   else condition=previous?"created_at < date('now','localtime')":
    "created_at >= date('now','localtime') AND created_at < date('now','localtime','+1 day')";
   if(!credit&&!string.IsNullOrEmpty(chosenCustomer))
    condition+=" AND TRIM(COALESCE(customer_name,''))=@customer";
   return condition;
  }
  string SalesFilterParameter(){return selectedDate||selectedMonth?"@date":null;}
  object SalesFilterValue(){
   if(selectedMonth)return monthFilter.Value.ToString("yyyy-MM-01");
   return selectedDate?(object)dateFilter.Value.ToString("yyyy-MM-dd"):null;
  }
  DataTable QueryFiltered(string sql){
   using(var connection=new SQLiteConnection(new SQLiteConnectionStringBuilder{
    DataSource=db,ReadOnly=true,FailIfMissing=true}.ToString())){
    connection.Open();
    using(var command=new SQLiteCommand(sql,connection)){
     if(selectedMonth)command.Parameters.AddWithValue("@date",monthFilter.Value.ToString("yyyy-MM-01"));
     else if(selectedDate)command.Parameters.AddWithValue("@date",dateFilter.Value.ToString("yyyy-MM-dd"));
     if(selectedRange){
      command.Parameters.AddWithValue("@start",dateFilter.Value.ToString("yyyy-MM-dd"));
      command.Parameters.AddWithValue("@end",rangeEnd.Value.ToString("yyyy-MM-dd"));
     }
     if(!string.IsNullOrEmpty(chosenCustomer))command.Parameters.AddWithValue("@customer",chosenCustomer);
     var result=new DataTable();
     using(var adapter=new SQLiteDataAdapter(command))adapter.Fill(result);
     return result;
    }
   }
  }
  // Total de TODAS as vendas da data, mesmo fora das 3000 linhas carregadas.
  void DisplayDayTotal(string dateTime){
   DateTime day;
   if(string.IsNullOrWhiteSpace(dateTime)||dateTime.Length<10||
      !DateTime.TryParseExact(dateTime.Substring(0,10),"yyyy-MM-dd",
       System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out day))return;
   var result=Query("SELECT COUNT(*) AS quantidade, COALESCE(SUM(gross_total),0) AS total FROM sales "+
    "WHERE created_at>=@day AND created_at<date(@day,'+1 day')","@day",day.ToString("yyyy-MM-dd"));
   long quantity=Convert.ToInt64(result.Rows[0]["quantidade"]);
   decimal amount=Convert.ToDecimal(result.Rows[0]["total"]);
   string value="R$ "+amount.ToString("N2");
   bool today=day.Date==DateTime.Today;
   headerDayCaption.Text=today?"Total do Dia":"Total da Data";
   headerToday.Text=value;
   footerCount.Text=today?"Vendas do Dia: "+quantity.ToString("N0"):
    "Vendas em "+day.ToString("dd/MM/yyyy")+": "+quantity.ToString("N0");
   footerToday.Text=today?"Total Vendido Hoje: "+value:
    "Total em "+day.ToString("dd/MM/yyyy")+": "+value;
  }
  string SalesFilterTitle(){
   return selectedRange?"Vendas de "+dateFilter.Value.ToString("dd/MM/yyyy")+" a "+rangeEnd.Value.ToString("dd/MM/yyyy"):selectedMonth?"Vendas de "+monthFilter.Value.ToString("MMMM yyyy"):selectedDate?"Vendas de "+dateFilter.Value.ToString("dd/MM/yyyy"):previous?"Vendas anteriores":"Vendas de hoje";
  }
  // Numero exibido recalculado pela data e hora real a cada abertura da lista.
  // Ex.: uma venda lançada hoje com data 18/11 entra ANTES de 20/11.
  // IDs imutáveis preservam Fiado, itens, pagamentos, cupons e auditorias.
  void PrepareSalesList(DataTable rows){
   var positions=new System.Collections.Generic.Dictionary<long,long>();
   using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,ReadOnly=true,FailIfMissing=true}.ToString())){
    conn.Open();
    using(var cmd=new SQLiteCommand("SELECT id FROM sales ORDER BY datetime(created_at),id",conn))
    using(var rd=cmd.ExecuteReader()){
     long position=0;while(rd.Read())positions[Convert.ToInt64(rd["id"])]=++position;
    }
   }
   var sequence=rows.Columns.Add("Ordem cronológica",typeof(long));
   var display=rows.Columns.Add("Venda para consultar",typeof(string));display.SetOrdinal(0);
   foreach(DataRow item in rows.Rows){
    long id=Convert.ToInt64(item["venda"]);long sequenceNumber;
    if(!positions.TryGetValue(id,out sequenceNumber))sequenceNumber=0;
    item[sequence]=sequenceNumber;
    item[display]="Venda nº "+sequenceNumber+"  |  "+Convert.ToString(item["cliente"])+"  |  "+Convert.ToString(item["data"])+"  |  R$ "+Convert.ToDecimal(item["total"]).ToString("N2");
   }
  }
  void ConfigureSalesColumns(){
   if(credit||master.Columns.Count==0)return;
   master.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   if(!master.Columns.Contains(BulkCheckColumn))master.Columns.Add(new DataGridViewCheckBoxColumn{Name=BulkCheckColumn,HeaderText="Sel.",Width=49,MinimumWidth=49,AutoSizeMode=DataGridViewAutoSizeColumnMode.None,SortMode=DataGridViewColumnSortMode.NotSortable,ThreeState=false,TrueValue=true,FalseValue=false});
   master.ReadOnly=false;
   // A numeracao exibida e a ordem cronologica; a chave ID continua intacta.
   foreach(DataGridViewColumn col in master.Columns){
    col.Visible=col.Name==BulkCheckColumn||col.Name=="Ordem cronológica"||col.Name=="cliente"||col.Name=="data"||col.Name=="itens"||col.Name=="total";
    col.ReadOnly=col.Name!=BulkCheckColumn;
   }
   var check=master.Columns[BulkCheckColumn];check.DisplayIndex=0;
   var number=master.Columns["Ordem cronológica"];
   number.HeaderText="Nº Venda";number.DisplayIndex=1;number.FillWeight=74;number.MinimumWidth=73;
   var client=master.Columns["cliente"];
   client.HeaderText="Cliente";client.DisplayIndex=3;client.FillWeight=183;client.MinimumWidth=130;
   var date=master.Columns["data"];
   date.HeaderText="Data / Hora";date.DisplayIndex=2;date.FillWeight=160;date.MinimumWidth=122;
   var items=master.Columns["itens"];
   items.HeaderText="Itens";items.DisplayIndex=4;items.FillWeight=52;items.MinimumWidth=51;
   var total=master.Columns["total"];
   total.HeaderText="Total (R$)";total.DisplayIndex=5;total.FillWeight=100;total.MinimumWidth=90;
   total.DefaultCellStyle.Format="N2";
   total.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
   number.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
   items.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
   SetAllSaleChecks(false);
  }

  void LoadMaster(){
   if(loadingMaster||IsDisposed||Disposing)return;
   loadingMaster=true;
   try{
    bool chronologicalHistory=!credit&&(previous||selectedRange||selectedMonth||selectedDate);
    string filteredSalesSql=credit?"":SalesWithDailyTotalsSql()+" WHERE "+
     SalesFilterSql().Replace("created_at","s.created_at");
    var rows=credit?
     Query("SELECT COALESCE(NULLIF(TRIM(customer_name),''),'SEM CLIENTE') AS cliente,COUNT(*) AS vendas,SUM(COALESCE(gross_total,0)) AS total_fiado FROM sales WHERE UPPER(COALESCE(payment_method,'')) LIKE '%FIADO%' GROUP BY COALESCE(NULLIF(TRIM(customer_name),''),'SEM CLIENTE') ORDER BY cliente"):
     QueryFiltered(chronologicalHistory?
      // Selecionar as 3.000 vendas mais recentes e APRESENTAR em ordem crescente.
      // Assim vendas retroativas entram antes de datas posteriores sem fazer
      // sumir as vendas recentes quando o banco tiver mais de 3.000 registros.
      "SELECT * FROM ("+filteredSalesSql+
       " ORDER BY datetime(s.created_at) DESC,s.id DESC LIMIT 3000) historico "+
       "ORDER BY datetime(historico.data) ASC,historico.venda ASC":
      // Vendas do dia ainda mostram as mais recentes primeiro.
      filteredSalesSql+" ORDER BY datetime(s.created_at) DESC,s.id DESC LIMIT 3000");
    if(!credit)PrepareSalesList(rows);
    master.DataSource=rows;
    if(!credit){
     ConfigureSalesColumns();
     if(chronologicalHistory&&master.Rows.Count>0){
      // A lista de Vendas Anteriores permanece em ordem crescente,
      // mas inicia selecionando a venda mais recente para preservar
      // o resumo da data exibido nos indicadores e na tela de detalhes.
      var recent=master.Rows[master.Rows.Count-1];
      master.ClearSelection();
      recent.Selected=true;
      master.CurrentCell=recent.Cells["data"];
     }
     var listTitle=Controls.Find("amzgSalesListTitle",true).FirstOrDefault() as Label;
     if(listTitle!=null)listTitle.Text="  "+SalesFilterTitle()+
      (rows.Rows.Count>=3000?(chronologicalHistory?" (3.000 mais recentes em ordem por data)":" (primeiras 3.000)"):"");
     var totals=QueryFiltered("SELECT COUNT(*) AS quantidade,COALESCE(SUM(gross_total),0) AS total "+
      "FROM sales WHERE "+SalesFilterSql());
     var daily=Query("SELECT COUNT(*) AS quantidade,COALESCE(SUM(gross_total),0) AS total "+
      "FROM sales WHERE created_at >= date('now','localtime') "+
      "AND created_at < date('now','localtime','+1 day')");
     var monthly=Query("SELECT COUNT(*) AS quantidade,COALESCE(SUM(gross_total),0) AS total "+
      "FROM sales WHERE created_at >= @date AND created_at < date(@date,'+1 month')",
      "@date",(selectedMonth?monthFilter.Value:DateTime.Today).ToString("yyyy-MM-01"));
     long selectedCount=Convert.ToInt64(totals.Rows[0]["quantidade"]);
     long todayCount=Convert.ToInt64(daily.Rows[0]["quantidade"]);
     decimal todayTotal=Convert.ToDecimal(daily.Rows[0]["total"]);
     decimal monthlyTotal=Convert.ToDecimal(monthly.Rows[0]["total"]);
     string dayText="R$ "+todayTotal.ToString("N2");
     string monthText="R$ "+monthlyTotal.ToString("N2");
     footerCount.Text="Vendas do Dia: "+todayCount.ToString("N0");
     footerToday.Text="Total Vendido Hoje: "+dayText;
     footerMonth.Text="Total do Mês: "+monthText;
     headerDayCaption.Text="Total do Dia";
     headerToday.Text=dayText;
     headerMonth.Text=monthText;
     if(rows.Rows.Count==0&&selectedDate)DisplayDayTotal(dateFilter.Value.ToString("yyyy-MM-dd"));
     summary.Text=SalesFilterTitle()+" | Quantidade: "+selectedCount+
      " | TOTAL VENDIDO: R$ "+Convert.ToDecimal(totals.Rows[0]["total"]).ToString("N2")+
      " | TOTAL DO MÊS: "+monthText;
    }
   }catch(Exception ex){MessageBox.Show(ex.Message,"Erro ao abrir módulo");}
   finally{loadingMaster=false;if(credit)LoadDetails();else if(selectedDate)DisplayDayTotal(dateFilter.Value.ToString("yyyy-MM-dd"));else if(previous&&master.CurrentRow!=null)DisplayDayTotal(Convert.ToString(master.CurrentRow.Cells["data"].Value));}
  }

  void ShowSaleItems(){
   try{
    long id=SelectedSale();
    detailOpen=true;
    try{using(var dialog=BuildSaleItemsWindow(id))dialog.ShowDialog(this);}
    finally{detailOpen=false;LoadMaster();}
   }catch(Exception ex){
    MessageBox.Show("Não foi possível abrir os produtos: "+ex.Message,
     "Vendas",MessageBoxButtons.OK,MessageBoxIcon.Error);
   }
  }
  // Janela de detalhes isolada para validar em Windows com tamanhos diferentes.
  // O cabecalho nao compartilha Dock.Top com a tabela nem com a calculadora.
  internal Form BuildSaleItemsWindow(long id){
   var sale=Query(
    "SELECT created_at,customer_name,gross_total,payment_method FROM sales WHERE id=@id",
    "@id",id);
   if(sale.Rows.Count==0)throw new InvalidOperationException("Venda não encontrada.");
   var items=Query(
    "SELECT id AS item_id,barcode AS 'Código',name AS 'Produto',quantity AS 'Quantidade',"+
    "unit_price AS 'Preço (R$)',total AS 'Valor (R$)' "+
    "FROM sale_items WHERE sale_id=@id ORDER BY id","@id",id);
   var area=Screen.FromControl(this).WorkingArea;
   int width=Math.Min(950,Math.Max(640,area.Width-56));
   int height=Math.Min(620,Math.Max(430,area.Height-80));
   var dialog=new StyledDialogForm{
    Name="amzgSalesItemsDialog",
    Text="Produtos da venda #"+id,
    Width=width,Height=height,
    MinimumSize=new Size(Math.Min(630,width),Math.Min(420,height)),
    AutoScaleMode=AutoScaleMode.Font,
    Font=new Font("Segoe UI",10f),
    StartPosition=FormStartPosition.CenterParent,
    FormBorderStyle=FormBorderStyle.Sizable,
    BackColor=Color.FromArgb(229,242,255)
   };
   var body=new TableLayoutPanel{
    Name="amzgSalesItemsBody",Dock=DockStyle.Fill,
    ColumnCount=1,RowCount=5,
    BackColor=Color.FromArgb(229,242,255),
    Margin=Padding.Empty,Padding=new Padding(10,8,10,10)
   };
   body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   body.RowStyles.Add(new RowStyle(SizeType.Absolute,104));
   body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   body.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
   body.RowStyles.Add(new RowStyle(SizeType.Absolute,84));
   body.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
   var header=new Label{
    Name="amzgSalesItemsHeader",Dock=DockStyle.Fill,
    Margin=new Padding(0,0,0,8),Padding=new Padding(14,8,10,8),
    TextAlign=ContentAlignment.MiddleLeft,AutoSize=false,
    Font=new Font("Segoe UI",11f,FontStyle.Bold),
    ForeColor=Color.FromArgb(20,73,158),
    BackColor=Color.FromArgb(221,238,255)
   };
   var totalLabel=new Label{Name="amzgSalesItemsTotal",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight,Font=new Font("Segoe UI",14f,FontStyle.Bold),ForeColor=Color.FromArgb(182,29,49)};

   var list=new DataGridView{
    Name="amzgSalesItemsGrid",Dock=DockStyle.Fill,
    Margin=Padding.Empty,
    ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
    RowHeadersVisible=false,MultiSelect=false,
    SelectionMode=DataGridViewSelectionMode.FullRowSelect,
    AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None,
    ColumnHeadersVisible=true,ColumnHeadersHeight=48,
    ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
    RowTemplate={Height=36},ScrollBars=ScrollBars.Both,
    BackgroundColor=Color.White,BorderStyle=BorderStyle.None,
    EnableHeadersVisualStyles=false,Font=new Font("Segoe UI",10f)
   };
   list.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(22,75,160);
   list.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
   list.ColumnHeadersDefaultCellStyle.SelectionBackColor=Color.FromArgb(22,75,160);
   list.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",10f,FontStyle.Bold);
   list.ColumnHeadersDefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleLeft;
   list.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.True;
   list.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(238,244,252);
   Action fitColumns=()=>{
    if(list.IsDisposed||list.ClientSize.Width<100)return;
    string[] names={"Código","Produto","Quantidade","Preço (R$)","Valor (R$)"};
    if(names.Any(n=>!list.Columns.Contains(n)))return;
    if(list.Columns.Contains("item_id"))list.Columns["item_id"].Visible=false;
    int inner=Math.Max(0,list.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-6);
    bool compact=inner<750;
    int barcode=compact?90:120;
    int qty=compact?80:100;
    int price=compact?92:115;
    int value=compact?92:115;
    int product=Math.Max(130,inner-barcode-qty-price-value);
    int[] widths={barcode,product,qty,price,value};
    for(int i=0;i<names.Length;i++){
     var col=list.Columns[names[i]];
     col.Visible=true;col.AutoSizeMode=DataGridViewAutoSizeColumnMode.None;
     col.MinimumWidth=widths[i];
     if(col.Width!=widths[i])col.Width=widths[i];
     col.HeaderText=names[i];
     col.DisplayIndex=i;
     col.DefaultCellStyle.WrapMode=DataGridViewTriState.False;
    }
    list.Columns["Quantidade"].DefaultCellStyle.Format="0.###";
    list.Columns["Preço (R$)"].DefaultCellStyle.Format="N2";
    list.Columns["Valor (R$)"].DefaultCellStyle.Format="N2";
    foreach(string name in new[]{"Quantidade","Preço (R$)","Valor (R$)"})
     list.Columns[name].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
    list.ColumnHeadersVisible=true;
    if(list.ColumnHeadersHeight<48)list.ColumnHeadersHeight=48;
   };
   list.DataBindingComplete+=(sender,args)=>fitColumns();
   list.SizeChanged+=(sender,args)=>fitColumns();
   body.Controls.Add(header,0,0);
   body.Controls.Add(list,0,1);
   body.Controls.Add(totalLabel,0,2);
   Action refreshDetail=()=>{
    var current=Query("SELECT created_at,customer_name,gross_total,payment_method FROM sales WHERE id=@id","@id",id);
    if(current.Rows.Count==0){dialog.Close();return;}
    var row=current.Rows[0];
    var ordinal=Query("SELECT COUNT(*) FROM sales WHERE datetime(created_at)<datetime((SELECT created_at FROM sales WHERE id=@id)) OR (datetime(created_at)=datetime((SELECT created_at FROM sales WHERE id=@id)) AND id<=@id)","@id",id);
    string number=Convert.ToString(ordinal.Rows[0][0]);
    dialog.Text="Detalhes da venda nº "+number;
    header.Text="DETALHES DA VENDA Nº "+number+Environment.NewLine+"Cliente: "+Convert.ToString(row["customer_name"])+Environment.NewLine+"Data e hora: "+Convert.ToString(row["created_at"])+"  |  Pagamento: "+Convert.ToString(row["payment_method"]);
    totalLabel.Text="Total da venda: R$ "+Convert.ToDecimal(row["gross_total"]).ToString("N2");
    list.DataSource=Query("SELECT id AS item_id,barcode AS 'Código',name AS 'Produto',quantity AS 'Quantidade',unit_price AS 'Preço (R$)',total AS 'Valor (R$)' FROM sale_items WHERE sale_id=@id ORDER BY id","@id",id);
    fitColumns();
   };
   Action<Action> run=action=>{
    long? oldSale=detailSaleId;long oldItem=detailItemId;Form oldOwner=detailOwner;
    detailSaleId=id;detailOwner=dialog;
    detailItemId=list.CurrentRow!=null&&list.Columns.Contains("item_id")?Convert.ToInt64(list.CurrentRow.Cells["item_id"].Value):0;
    try{action();refreshDetail();}
    finally{detailSaleId=oldSale;detailItemId=oldItem;detailOwner=oldOwner;}
   };
   var commands=new TableLayoutPanel{Name="amzgSalesItemsActions",Dock=DockStyle.Fill,ColumnCount=4,RowCount=2,Margin=Padding.Empty};
   for(int i=0;i<4;i++)commands.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25f));
   for(int i=0;i<2;i++)commands.RowStyles.Add(new RowStyle(SizeType.Percent,50));
   string[] captions={"Editar produto","Alterar quantidade","Alterar preço","Corrigir cliente do fiado","Alterar data e hora","Gerar comprovante","Inserir produto","Exportar itens CSV"};
   Action[] handlers={ChangeProduct,ChangeProduct,ChangeProduct,EditSaleCustomer,EditSaleDate,()=>{try{string file=PdvForm.CreateSaleReceiptPdfForDatabase(db,id);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Comprovante");}},()=>{if(InsertProductIntoSale(dialog,id))LoadMaster();},ExportSale};
   for(int i=0;i<captions.Length;i++){
    int index=i;var btn=SalesButton("amzgSalesDetailAction"+i,captions[i],salesBlue);
    btn.Margin=new Padding(3);btn.Click+=(sender,args)=>run(handlers[index]);commands.Controls.Add(btn,i%4,i/4);
   }
   list.CellDoubleClick+=(sender,args)=>{if(args.RowIndex>=0)run(ChangeProduct);};
   body.Controls.Add(commands,0,3);
   var footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
   footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
   var save=SalesButton("amzgSalesDetailSave","Concluir alterações",Color.FromArgb(12,120,61));
   var close=SalesButton("amzgSalesDetailClose","Fechar janela",Color.FromArgb(190,20,32));
   save.Margin=new Padding(3);close.Margin=new Padding(3);
   save.Click+=(sender,args)=>{LoadMaster();dialog.Close();};close.Click+=(sender,args)=>dialog.Close();
   footer.Controls.Add(save,0,0);footer.Controls.Add(close,1,0);body.Controls.Add(footer,0,4);
   dialog.Controls.Add(body);
   refreshDetail();
   dialog.Shown+=(sender,args)=>fitColumns();
   return dialog;
  }
  long SelectedSale(){
   if(detailSaleId.HasValue)return detailSaleId.Value;
   if(master.CurrentRow==null||master.CurrentRow.IsNewRow||!master.Columns.Contains("venda"))throw new Exception("Selecione uma venda.");
   return Convert.ToInt64(master.CurrentRow.Cells["venda"].Value);
  }
  static void WriteAudit(SQLiteConnection conn,SQLiteTransaction tx,long sale,string action,string before,string after){
   using(var cmd=new SQLiteCommand("CREATE TABLE IF NOT EXISTS sales_edit_audit (id INTEGER PRIMARY KEY AUTOINCREMENT,sale_id INTEGER NOT NULL,action TEXT NOT NULL,before_value TEXT,after_value TEXT,changed_at TEXT NOT NULL)",conn,tx))cmd.ExecuteNonQuery();
   using(var cmd=new SQLiteCommand("INSERT INTO sales_edit_audit(sale_id,action,before_value,after_value,changed_at) VALUES(@id,@action,@before,@after,@at)",conn,tx)){
    cmd.Parameters.AddWithValue("@id",sale);cmd.Parameters.AddWithValue("@action",action);cmd.Parameters.AddWithValue("@before",before);cmd.Parameters.AddWithValue("@after",after);cmd.Parameters.AddWithValue("@at",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));cmd.ExecuteNonQuery();
   }
  }

  // Corrigir somente o titular de UMA venda fiada. Nao unifica cadastros:
  // pagamentos reais permanecem ligados ao sale_id e o credito antecipado
  // exige procedimento de estorno proprio para nao trocar a carteira do cliente.
  static bool CustomerEditTableExists(SQLiteConnection conn,SQLiteTransaction tx,string name){
   using(var cmd=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name",conn,tx)){
    cmd.Parameters.AddWithValue("@name",name);
    return Convert.ToInt64(cmd.ExecuteScalar())>0;
   }
  }
  static bool IsFiadoForCustomerEdit(SQLiteConnection conn,SQLiteTransaction tx,long sale,string method,string status){
   if((method??"").IndexOf("FIADO",StringComparison.OrdinalIgnoreCase)>=0||
      (status??"").IndexOf("FIADO",StringComparison.OrdinalIgnoreCase)>=0)return true;
   if(!CustomerEditTableExists(conn,tx,"sale_payments"))return false;
   using(var cmd=new SQLiteCommand(
    "SELECT COUNT(*) FROM sale_payments WHERE sale_id=@sale AND UPPER(COALESCE(payment_method,'')) LIKE '%FIADO%'",conn,tx)){
    cmd.Parameters.AddWithValue("@sale",sale);
    return Convert.ToInt64(cmd.ExecuteScalar())>0;
   }
  }
  static bool HasCustomerCreditForSale(SQLiteConnection conn,SQLiteTransaction tx,long sale){
   if(CustomerEditTableExists(conn,tx,"credit_payments")){
    using(var cmd=new SQLiteCommand(
     "SELECT COUNT(*) FROM credit_payments WHERE sale_id=@sale AND UPPER(TRIM(COALESCE(payment_method,'')))='CREDITO_CLIENTE'",conn,tx)){
     cmd.Parameters.AddWithValue("@sale",sale);
     if(Convert.ToInt64(cmd.ExecuteScalar())>0)return true;
    }
   }
   if(CustomerEditTableExists(conn,tx,"customer_credit_entries")){
    bool hasSaleId=false;
    using(var cmd=new SQLiteCommand("PRAGMA table_info(customer_credit_entries)",conn,tx))
    using(var reader=cmd.ExecuteReader()){
     while(reader.Read())if(string.Equals(Convert.ToString(reader["name"]),"sale_id",StringComparison.OrdinalIgnoreCase))
      hasSaleId=true;
    }
    if(hasSaleId)using(var cmd=new SQLiteCommand(
     "SELECT COUNT(*) FROM customer_credit_entries WHERE sale_id=@sale",conn,tx)){
     cmd.Parameters.AddWithValue("@sale",sale);
     if(Convert.ToInt64(cmd.ExecuteScalar())>0)return true;
    }
   }
   return false;
  }
  void EditSaleCustomer(){
   if(credit)return;
   try{
    long sale=SelectedSale();
    string oldName,method,status,date;
    decimal total,paid;
    var customers=new System.Collections.Generic.List<string>();
    using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,ReadOnly=true,FailIfMissing=true}.ToString())){
     conn.Open();
     using(var cmd=new SQLiteCommand(
      "SELECT COALESCE(customer_name,'') AS name,COALESCE(payment_method,'') AS method,"+
      "COALESCE(status,'') AS status,COALESCE(created_at,'') AS date,COALESCE(gross_total,0) AS total "+
      "FROM sales WHERE id=@sale",conn)){
      cmd.Parameters.AddWithValue("@sale",sale);
      using(var rd=cmd.ExecuteReader()){
       if(!rd.Read())throw new Exception("Venda não encontrada.");
       oldName=Convert.ToString(rd["name"]).Trim();
       method=Convert.ToString(rd["method"]);
       status=Convert.ToString(rd["status"]);
       date=Convert.ToString(rd["date"]);
       total=Convert.ToDecimal(rd["total"]);
      }
     }
     if(!IsFiadoForCustomerEdit(conn,null,sale,method,status))
      throw new Exception("Esta ferramenta é exclusiva para vendas com pagamento Fiado.");
     if(HasCustomerCreditForSale(conn,null,sale))
      throw new Exception("Esta venda usou crédito antecipado do cliente. A troca direta foi bloqueada para proteger os créditos e abatimentos. Faça primeiro a correção auditada desse crédito no módulo Fiado.");
     paid=0m;
     if(CustomerEditTableExists(conn,null,"credit_payments"))
      using(var cmd=new SQLiteCommand("SELECT COALESCE(SUM(amount),0) FROM credit_payments WHERE sale_id=@sale",conn)){
       cmd.Parameters.AddWithValue("@sale",sale);
       paid=Convert.ToDecimal(cmd.ExecuteScalar());
      }
     // Fonte unica: exatamente os nomes visiveis em Cadastro de Clientes
     // (cadastro formal e nomes preservados de Vendas/Fiado), sem excluidos.
     foreach(var entry in ModuloConsultaForm.ReadVisibleClients(conn)){
      string value=entry.Item1.Trim();
      if(value.Length>0&&!string.Equals(value,"Consumidor",StringComparison.OrdinalIgnoreCase)&&
         !string.Equals(value,"SEM CLIENTE",StringComparison.OrdinalIgnoreCase))customers.Add(value);
     }
    }
    if(customers.Count==0)throw new Exception("Não foram encontrados clientes visíveis no Cadastro de Clientes.");
    using(var dlg=new StyledDialogForm{
     Text="Corrigir cliente de venda Fiado #"+sale,Width=660,Height=365,
     StartPosition=FormStartPosition.CenterParent,
     FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
     Font=new Font("Segoe UI",10f),BackColor=Color.FromArgb(245,249,254)
    }){
     var title=new Label{Text="CORRIGIR CLIENTE DA VENDA FIADA",Left=18,Top=12,Width=610,Height=30,
      Font=new Font("Segoe UI",13f,FontStyle.Bold),ForeColor=Color.FromArgb(19,68,151)};
     var origin=new Label{Text="Venda #"+sale+"  |  "+date+"\nCliente atual: "+(oldName.Length==0?"SEM CLIENTE":oldName),
      Left=18,Top=53,Width=610,Height=50};
     var values=new Label{Text="Total da venda: R$ "+total.ToString("N2")+
      "   |   Pago: R$ "+paid.ToString("N2")+"   |   Em aberto: R$ "+(total-paid).ToString("N2"),
      Left=18,Top=107,Width=610,Height=27,Font=new Font("Segoe UI",9.2f,FontStyle.Bold)};
     var selectLabel=new Label{Text="Pesquisar cliente correto no Cadastro de Clientes ("+customers.Count+" nomes):",Left=18,Top=144,Width=610,Height=23};
     var choice=new ComboBox{Left=18,Top=171,Width=610,Height=31,
      DropDownStyle=ComboBoxStyle.DropDown,AutoCompleteMode=AutoCompleteMode.SuggestAppend,
      AutoCompleteSource=AutoCompleteSource.ListItems,MaxDropDownItems=24,IntegralHeight=false,DropDownHeight=360};
     choice.Items.AddRange(customers.Cast<object>().ToArray());
     var notice=new Label{Text="Somente esta venda será transferida. Produtos, valores, pagamentos, estoque e o cadastro anterior permanecem intactos.",
      Left=18,Top=214,Width=610,Height=44,ForeColor=Color.FromArgb(123,56,39)};
     var save=new Button{Text="Salvar cliente correto",Left=18,Top=267,Width=230,Height=35,
      BackColor=Color.FromArgb(20,81,170),ForeColor=Color.White,DialogResult=DialogResult.OK};
     var cancel=new Button{Text="Cancelar",Left=267,Top=267,Width=130,Height=35,DialogResult=DialogResult.Cancel};
     dlg.Controls.AddRange(new Control[]{title,origin,values,selectLabel,choice,notice,save,cancel});
     dlg.AcceptButton=save;dlg.CancelButton=cancel;
     if(dlg.ShowDialog(detailOwner??this)!=DialogResult.OK)return;
     string entered=choice.Text.Trim();
     string newName=customers.FirstOrDefault(name=>string.Equals(name,entered,StringComparison.OrdinalIgnoreCase));
     if(string.IsNullOrEmpty(newName))throw new Exception("Selecione um cliente existente na lista. Nenhuma venda foi alterada.");
     if(string.Equals(oldName,newName,StringComparison.OrdinalIgnoreCase)){
      MessageBox.Show("Esta venda já está vinculada ao cliente selecionado.");return;
     }
     string confirm="Alterar SOMENTE a venda fiada #"+sale+"?\n\nDe: "+
      (oldName.Length==0?"SEM CLIENTE":oldName)+"\nPara: "+newName+
      "\n\nTotal: R$ "+total.ToString("N2")+" | Pago: R$ "+paid.ToString("N2")+
      " | Saldo: R$ "+(total-paid).ToString("N2")+
      "\n\nO saldo desta venda passará ao novo cliente. Pagamentos recebidos, itens, estoque e limites do Fiado não serão alterados. Um backup e registro de auditoria serão criados.";
     if(MessageBox.Show(this,confirm,"Confirmar correção do cliente",MessageBoxButtons.YesNo,
      MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;

     using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,FailIfMissing=true}.ToString())){
      conn.Open();
      string directory=Path.GetDirectoryName(db);
      string config=Path.Combine(directory,"backup-location.txt");
      string backupFolder=File.Exists(config)?File.ReadAllText(config).Trim():Path.Combine(directory,"Backups");
      if(string.IsNullOrWhiteSpace(backupFolder)||!Path.IsPathRooted(backupFolder))
       throw new Exception("Pasta de backup inválida. Correção cancelada.");
      Directory.CreateDirectory(backupFolder);
      string backup=Path.Combine(backupFolder,"antes-corrigir-cliente-fiado-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".db");
      // O backup deve ser concluido e validado antes de modificar uma venda.
      using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup,FailIfMissing=false}.ToString())){
       copy.Open();conn.BackupDatabase(copy,"main","main",-1,null,0);
       using(var check=new SQLiteCommand("PRAGMA integrity_check",copy))
        if(!string.Equals(Convert.ToString(check.ExecuteScalar()),"ok",StringComparison.OrdinalIgnoreCase))
         throw new Exception("Backup de segurança inválido. Nenhum dado foi modificado.");
      }
      if(new FileInfo(backup).Length==0)throw new Exception("Backup vazio. Nenhum dado foi modificado.");
      using(var tx=conn.BeginTransaction()){
       string currentName,currentMethod,currentStatus;
       using(var cmd=new SQLiteCommand(
        "SELECT COALESCE(customer_name,''),COALESCE(payment_method,''),COALESCE(status,'') FROM sales WHERE id=@sale",conn,tx)){
        cmd.Parameters.AddWithValue("@sale",sale);
        using(var rd=cmd.ExecuteReader()){
         if(!rd.Read())throw new Exception("Venda não encontrada. Nenhum dado foi modificado.");
         currentName=Convert.ToString(rd[0]).Trim();
         currentMethod=Convert.ToString(rd[1]);
         currentStatus=Convert.ToString(rd[2]);
        }
       }
       if(!string.Equals(currentName,oldName,StringComparison.OrdinalIgnoreCase))
        throw new Exception("O cliente da venda foi alterado durante a operação. Atualize a lista.");
       if(!IsFiadoForCustomerEdit(conn,tx,sale,currentMethod,currentStatus))
        throw new Exception("A venda deixou de ser Fiado. Correção cancelada.");
       if(HasCustomerCreditForSale(conn,tx,sale))
        throw new Exception("A venda possui crédito antecipado. Correção bloqueada para não perder saldo.");
       // Revalidar a mesma origem que aparece em Cadastro de Clientes:
       // nomes da tabela customers OU nomes existentes nas vendas.
       bool stillVisible=false;
       if(CustomerEditTableExists(conn,tx,"customers"))
        using(var check=new SQLiteCommand("SELECT COUNT(*) FROM customers WHERE TRIM(name)=@name COLLATE NOCASE",conn,tx)){
         check.Parameters.AddWithValue("@name",newName);
         stillVisible=Convert.ToInt64(check.ExecuteScalar())>0;
        }
       if(!stillVisible)
        using(var check=new SQLiteCommand("SELECT COUNT(*) FROM sales WHERE TRIM(customer_name)=@name COLLATE NOCASE",conn,tx)){
         check.Parameters.AddWithValue("@name",newName);
         stillVisible=Convert.ToInt64(check.ExecuteScalar())>0;
        }
       if(CustomerEditTableExists(conn,tx,"deleted_customer_names"))
        using(var check=new SQLiteCommand("SELECT COUNT(*) FROM deleted_customer_names WHERE TRIM(customer_name)=@name COLLATE NOCASE",conn,tx)){
         check.Parameters.AddWithValue("@name",newName);
         if(Convert.ToInt64(check.ExecuteScalar())>0)stillVisible=false;
        }
       if(!stillVisible)
        throw new Exception("O cliente deixou de estar visível em Cadastro de Clientes. Atualize a lista e tente novamente.");
       if(FiadoAccountLedger.Received(conn,tx,oldName)>0m)
        throw new Exception("O cliente possui pagamentos gerais no Fiado. Transfira a conta completa com o historico para evitar saldo incorreto.");
       using(var cmd=new SQLiteCommand(
        "UPDATE sales SET customer_name=@newName WHERE id=@sale AND TRIM(COALESCE(customer_name,''))=@oldName COLLATE NOCASE",conn,tx)){
        cmd.Parameters.AddWithValue("@newName",newName);
        cmd.Parameters.AddWithValue("@sale",sale);
        cmd.Parameters.AddWithValue("@oldName",oldName);
        if(cmd.ExecuteNonQuery()!=1)throw new Exception("A venda mudou durante a operação. Nenhum dado foi alterado.");
       }
       WriteAudit(conn,tx,sale,"CORRIGIR_CLIENTE_FIADO",oldName,newName);
       tx.Commit();
      }
      LoadCustomerOptions();LoadMaster();
      foreach(DataGridViewRow row in master.Rows)
       if(Convert.ToInt64(row.Cells["venda"].Value)==sale){
        master.CurrentCell=row.Cells["cliente"];break;
       }
      LoadDetails();
      MessageBox.Show(this,"Cliente da venda #"+sale+" atualizado para "+newName+
       ".\nOs pagamentos e itens foram preservados.\nBackup: "+backup,
       "Correção concluída",MessageBoxButtons.OK,MessageBoxIcon.Information);
     }
    }
   }catch(Exception ex){MessageBox.Show(this,ex.Message,"Correção do cliente não concluída",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  }

  // Marcacao explicita, independente da linha em foco. Nunca altera vendas ocultas pelo filtro.
  DataGridViewRow[] CheckedSaleRows(){
   if(credit||!master.Columns.Contains(BulkCheckColumn))return new DataGridViewRow[0];
   return master.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow&&object.Equals(r.Cells[BulkCheckColumn].Value,true)).ToArray();
  }
  void RefreshBulkSelection(){
   if(bulkSelectionCount==null)return;
   int count=CheckedSaleRows().Length;
   bulkSelectionCount.Text=count+" selecionada"+(count==1?"":"s");
   bulkDateButton.Enabled=count>0;bulkClear.Enabled=count>0;
   bulkSelectAll.Enabled=master.Rows.Count>0&&count<master.Rows.Count;
  }
  void SetAllSaleChecks(bool value){
   if(credit||!master.Columns.Contains(BulkCheckColumn))return;
   if(master.IsCurrentCellInEditMode)master.EndEdit();
   changingChecks=true;
   try{foreach(DataGridViewRow r in master.Rows)if(!r.IsNewRow)r.Cells[BulkCheckColumn].Value=value;}
   finally{changingChecks=false;RefreshBulkSelection();}
  }
  // Backup unico antes da escrita, transacao atomica e auditoria individual.
  // Os IDs, itens, valores e recebimentos ficam intocados.
  int ApplyBulkSaleDate(long[] ids,string[] originals,DateTime date,TimeSpan time,bool changeDate,bool changeTime){
   if(ids==null||originals==null||ids.Length==0||ids.Length!=originals.Length||ids.Distinct().Count()!=ids.Length)
    throw new InvalidOperationException("Seleção inválida de vendas.");
   if(!changeDate&&!changeTime)throw new InvalidOperationException("Escolha data ou horário.");
   if(changeTime&&(time<TimeSpan.Zero||time>=TimeSpan.FromDays(1)))throw new InvalidOperationException("Horário inválido.");
   var culture=System.Globalization.CultureInfo.InvariantCulture;
   string[] corrected=new string[ids.Length];
   int changed=0;
   for(int i=0;i<ids.Length;i++){
    DateTime old;
    if(!DateTime.TryParse(originals[i],culture,System.Globalization.DateTimeStyles.None,out old))
     throw new InvalidOperationException("Data original inválida na venda #"+ids[i]+". Nenhuma venda alterada.");
    if(changeDate&&!changeTime&&originals[i].Length>=19&&originals[i].Substring(0,10)==old.ToString("yyyy-MM-dd",culture))
     corrected[i]=date.ToString("yyyy-MM-dd",culture)+originals[i].Substring(10);
    else corrected[i]=((changeDate?date.Date:old.Date)+(changeTime?time:old.TimeOfDay)).ToString("yyyy-MM-dd HH:mm:ss",culture);
    if(corrected[i]!=originals[i])changed++;
   }
   if(changed==0)return 0;
   using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,FailIfMissing=true}.ToString())){
    conn.Open();
    string backup=db+".antes-correcao-lote-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N")+".db";
    using(var saved=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
     saved.Open();conn.BackupDatabase(saved,"main","main",-1,null,0);
    }
    using(var tx=conn.BeginTransaction()){
     for(int i=0;i<ids.Length;i++){
      using(var check=new SQLiteCommand("SELECT created_at FROM sales WHERE id=@id",conn,tx)){
       check.Parameters.AddWithValue("@id",ids[i]);
       var current=check.ExecuteScalar();
       if(current==null||current==DBNull.Value||Convert.ToString(current)!=originals[i])
        throw new InvalidOperationException("Uma venda mudou desde a seleção. Nenhuma correção do lote foi gravada.");
      }
      if(corrected[i]==originals[i])continue;
      using(var cmd=new SQLiteCommand("UPDATE sales SET created_at=@after WHERE id=@id AND created_at=@before",conn,tx)){
       cmd.Parameters.AddWithValue("@after",corrected[i]);cmd.Parameters.AddWithValue("@id",ids[i]);cmd.Parameters.AddWithValue("@before",originals[i]);
       if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Venda não atualizada; lote cancelado.");
      }
      WriteAudit(conn,tx,ids[i],"ALTERAR_DATA_HORA_LOTE",originals[i],corrected[i]);
     }
     tx.Commit();
    }
   }
   return changed;
  }
  void EditCheckedSaleDates(){
   if(credit||bulkDateOpen)return;
   master.EndEdit();
   var rows=CheckedSaleRows();
   if(rows.Length==0){MessageBox.Show(this,"Marque uma ou mais vendas.","Vendas");return;}
   long[] ids=rows.Select(r=>Convert.ToInt64(r.Cells["venda"].Value)).ToArray();
   string[] originals=rows.Select(r=>Convert.ToString(r.Cells["data"].Value)).ToArray();
   DateTime initial;
   if(!DateTime.TryParse(originals[0],out initial)){MessageBox.Show(this,"Data original inválida.","Vendas");return;}
   bulkDateOpen=true;
   try{
    using(var dialog=new StyledDialogForm{Name="amzgSalesBulkDateDialog",Text="Corrigir data e hora em lote",Width=600,Height=365,MinimumSize=new Size(500,330),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.FromArgb(241,247,253)}){
     var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=6,Padding=new Padding(12)};
     body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));
     foreach(int h in new[]{43,35,43,43,59})body.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
     body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
     var title=new Label{Text=ids.Length+" venda(s) selecionada(s)",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,BackColor=salesBlue,ForeColor=Color.White,Font=new Font("Segoe UI",14f,FontStyle.Bold)};
     body.Controls.Add(title,0,0);body.SetColumnSpan(title,2);
     var intro=new Label{Text="Escolha o que deseja corrigir:",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",10f,FontStyle.Bold)};
     body.Controls.Add(intro,0,1);body.SetColumnSpan(intro,2);
     var dateCheck=new CheckBox{Name="amzgBulkChangeDate",Text="Alterar data",Checked=true,Dock=DockStyle.Fill,Font=new Font("Segoe UI",10f,FontStyle.Bold)};
     var timeCheck=new CheckBox{Name="amzgBulkChangeTime",Text="Alterar horário",Checked=false,Dock=DockStyle.Fill,Font=new Font("Segoe UI",10f,FontStyle.Bold)};
     var datePicker=new DateTimePicker{Name="amzgBulkDate",Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy",Value=initial,Dock=DockStyle.Fill,Margin=new Padding(3,7,3,3)};
     var timePicker=new DateTimePicker{Name="amzgBulkTime",Format=DateTimePickerFormat.Custom,CustomFormat="HH:mm:ss",ShowUpDown=true,Value=initial,Enabled=false,Dock=DockStyle.Fill,Margin=new Padding(3,7,3,3)};
     body.Controls.Add(dateCheck,0,2);body.Controls.Add(datePicker,1,2);
     body.Controls.Add(timeCheck,0,3);body.Controls.Add(timePicker,1,3);
     var note=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(19,65,126),Font=new Font("Segoe UI",9f)};
     body.Controls.Add(note,0,4);body.SetColumnSpan(note,2);
     var save=SalesButton("amzgBulkSave","Aplicar nas selecionadas",Color.FromArgb(15,118,65));
     var cancel=SalesButton("amzgBulkCancel","Cancelar",Color.FromArgb(185,30,45));cancel.DialogResult=DialogResult.Cancel;
     save.Margin=new Padding(3);cancel.Margin=new Padding(3);
     body.Controls.Add(cancel,0,5);body.Controls.Add(save,1,5);
     Action mode=()=>{
      datePicker.Enabled=dateCheck.Checked;timePicker.Enabled=timeCheck.Checked;save.Enabled=dateCheck.Checked||timeCheck.Checked;
      note.Text=timeCheck.Checked?(dateCheck.Checked?"Todas receberão a mesma data e hora.":"Somente o horário será igualado; as datas originais serão preservadas."):"Somente a data será alterada; cada venda mantém seu horário original.";
     };
     dateCheck.CheckedChanged+=(sender,args)=>mode();timeCheck.CheckedChanged+=(sender,args)=>mode();mode();
     save.Click+=(sender,args)=>{
      if(MessageBox.Show(dialog,"Confirmar a correção de "+ids.Length+" venda(s)?"+Environment.NewLine+
       (dateCheck.Checked?"Nova data: "+datePicker.Value.ToString("dd/MM/yyyy"): "Datas originais preservadas")+Environment.NewLine+
       (timeCheck.Checked?"Novo horário: "+timePicker.Value.ToString("HH:mm:ss"):"Horários originais preservados")+Environment.NewLine+
       "Será criado um backup antes da alteração. Os itens e pagamentos não serão modificados.","Confirmar correção em lote",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
      try{
       int count=ApplyBulkSaleDate(ids,originals,datePicker.Value,timePicker.Value.TimeOfDay,dateCheck.Checked,timeCheck.Checked);
       if(dateCheck.Checked){
        loadingMaster=true;
        try{previous=false;selectedRange=false;selectedMonth=false;selectedDate=true;dateFilter.Value=datePicker.Value.Date;rangeEnd.Value=datePicker.Value.Date;saleSearch.Clear();}finally{loadingMaster=false;}
       }
       LoadMaster();
       MessageBox.Show(dialog,count+" venda(s) atualizada(s). Totais e ordem cronológica recalculados.","Correção concluída",MessageBoxButtons.OK,MessageBoxIcon.Information);
       dialog.DialogResult=DialogResult.OK;
      }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Correção não concluída",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
     };
     dialog.Controls.Add(body);dialog.CancelButton=cancel;dialog.ShowDialog(this);
    }
   }finally{bulkDateOpen=false;}
  }
  void EditSaleDate(){
   try{
    long id=SelectedSale();var dt=Query("SELECT created_at FROM sales WHERE id=@id","@id",id);
    if(dt.Rows.Count==0)throw new Exception("Venda não encontrada.");
    string before=Convert.ToString(dt.Rows[0][0]);DateTime original;
    if(!DateTime.TryParse(before,out original))original=DateTime.Now;
    using(var dialog=new StyledDialogForm{Text="Corrigir data e hora da venda #"+id,Width=440,Height=260,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
     var dateLabel=new Label{Text="Data da venda",Left=16,Top=15,Width=385,Height=23};
     var datePicker=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy",Value=original,Left=16,Top=42,Width=385};
     var timeLabel=new Label{Text="Horário da venda (horas, minutos e segundos)",Left=16,Top=85,Width=385,Height=23};
     var timePicker=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="HH:mm:ss",ShowUpDown=true,Value=original,Left=16,Top=112,Width=385};
     var save=new Button{Text="Salvar data e hora",DialogResult=DialogResult.OK,Left=16,Top=161,Width=180,Height=34};
     var cancel=new Button{Text="Cancelar",DialogResult=DialogResult.Cancel,Left=218,Top=161,Width=120,Height=34};
     dialog.Controls.AddRange(new Control[]{dateLabel,datePicker,timeLabel,timePicker,save,cancel});
     dialog.AcceptButton=save;dialog.CancelButton=cancel;
     if(dialog.ShowDialog(detailOwner??this)!=DialogResult.OK)return;
     DateTime corrected=datePicker.Value.Date+timePicker.Value.TimeOfDay;
     string after=corrected.ToString("yyyy-MM-dd HH:mm:ss");
     if(after==before){MessageBox.Show("A data e a hora já estão corretas.");return;}
     if(MessageBox.Show("Alterar data/hora da venda #"+id+"?"+Environment.NewLine+
      "De: "+before+Environment.NewLine+"Para: "+after+Environment.NewLine+
      "Os totais de cada dia serão recalculados; itens, pagamentos e estoque não mudam.",
      "Confirmar correção de data e hora",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
     using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,FailIfMissing=true}.ToString())){
      conn.Open();
      string backup=db+".antes-correcao-data-hora-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
      using(var saved=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
       saved.Open();conn.BackupDatabase(saved,"main","main",-1,null,0);
      }
      using(var tx=conn.BeginTransaction()){
       using(var cmd=new SQLiteCommand("UPDATE sales SET created_at=@date WHERE id=@id",conn,tx)){
        cmd.Parameters.AddWithValue("@date",after);cmd.Parameters.AddWithValue("@id",id);
        if(cmd.ExecuteNonQuery()!=1)throw new Exception("Venda não atualizada.");
       }
       WriteAudit(conn,tx,id,"ALTERAR_DATA_HORA",before,after);tx.Commit();
      }
     }
     selectedDate=true;dateFilter.Value=corrected;LoadMaster();
    }
   }catch(Exception ex){MessageBox.Show(ex.Message,"Atualização não concluída");}
  }
  void DeleteSale(){
   try{
    long id=SelectedSale();
    if(MessageBox.Show("Excluir venda #"+id+"? Os itens e pagamentos serão removidos e registrados na auditoria. O estoque não será alterado.","Confirmar exclusão",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
    using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,FailIfMissing=true}.ToString())){
     conn.Open();using(var tx=conn.BeginTransaction()){
      var snapshot=new StringBuilder();
      foreach(string table in new[]{"sales","sale_items","sale_payments","credit_payments"}){
       string filter=table=="sales"?"id":"sale_id";
       using(var q=new SQLiteCommand("SELECT * FROM "+table+" WHERE "+filter+"=@id",conn,tx)){
        q.Parameters.AddWithValue("@id",id);
        using(var rd=q.ExecuteReader())while(rd.Read()){
         snapshot.Append(table).Append(":");
         for(int i=0;i<rd.FieldCount;i++)snapshot.Append(rd.GetName(i)).Append("=").Append(Convert.ToString(rd.GetValue(i))).Append(";");
         snapshot.AppendLine();
        }
       }
      }
      if(snapshot.Length==0)throw new Exception("Venda não encontrada.");
      WriteAudit(conn,tx,id,"EXCLUIR_VENDA",snapshot.ToString(),"EXCLUIDA");
      foreach(string table in new[]{"sale_items","sale_payments","credit_payments","sales"}){
       using(var q=new SQLiteCommand("DELETE FROM "+table+" WHERE "+(table=="sales"?"id":"sale_id")+"=@id",conn,tx)){
        q.Parameters.AddWithValue("@id",id);q.ExecuteNonQuery();
       }
      }
      tx.Commit();
     }
    }
    LoadMaster();MessageBox.Show("Venda excluída e registrada na auditoria.");
   }catch(Exception ex){MessageBox.Show(ex.Message,"Exclusão não concluída");}
  }

  // Edicao de produto em uma unica venda, mantendo todas as demais linhas.
  // O numero em destaque e EXCLUSIVAMENTE o total dessa venda,
  // incluindo descontos originais; nao exibe somatorio do dia/mes aqui.
  // Primeiro lista SOMENTE itens da venda selecionada. O catalogo de
  // produtos abre separadamente, apenas quando clicar Buscar substituto.
  // Mesma rotina de inclusao para o editor e a janela de detalhes, sempre pelo ID da venda.
  bool InsertProductIntoSale(Form dialog,long sale){
   try{
       var product=PickReplacementProduct(dialog,true);
       if(product==null)return false;
       decimal unitPrice=product["price"]==DBNull.Value?0m:Convert.ToDecimal(product["price"]);
       decimal unitCost=product["cost"]==DBNull.Value?0m:Convert.ToDecimal(product["cost"]);
       decimal qty=1m;
       using(var ask=new Form{Text="Inserir produto na venda #"+sale,
        StartPosition=FormStartPosition.CenterParent,Width=440,Height=245,
        FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
        var name=new Label{Left=15,Top=12,Width=390,Height=43,
         Text=Convert.ToString(product["name"]),AutoEllipsis=true};
        var qLabel=new Label{Left=15,Top=66,Width=100,Text="Quantidade"};
        var q=new NumericUpDown{Left=120,Top=63,Width=120,DecimalPlaces=3,
         Minimum=0.001m,Maximum=1000000m,Value=qty};
        var pLabel=new Label{Left=15,Top=106,Width=100,Text="Preço (R$)"};
        var p=new NumericUpDown{Left=120,Top=103,Width=120,DecimalPlaces=2,
         Maximum=1000000m,Value=Math.Max(0m,Math.Min(1000000m,unitPrice))};
        var ok=new Button{Text="Inserir na venda",Left=220,Top=149,Width=185,
         DialogResult=DialogResult.OK};
        ask.Controls.AddRange(new Control[]{name,qLabel,q,pLabel,p,ok});
        ask.AcceptButton=ok;
        if(ask.ShowDialog(dialog)!=DialogResult.OK)return false;
        qty=q.Value;unitPrice=p.Value;
       }
       decimal lineTotal=decimal.Round(qty*unitPrice,2);

       var confirm=MessageBox.Show(dialog,
        "Inserir "+Convert.ToString(product["name"])+" na venda #"+sale+
        " por R$ "+lineTotal.ToString("N2")+"? O estoque não será movimentado automaticamente.",
        "Confirmar inclusão",MessageBoxButtons.YesNo,MessageBoxIcon.Question);
       if(confirm!=DialogResult.Yes)return false;
       using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{
        DataSource=db,FailIfMissing=true}.ToString())){
        conn.Open();
        using(var tx=conn.BeginTransaction()){
         using(var check=new SQLiteCommand("SELECT (SELECT COALESCE(SUM(total),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0) FROM sales WHERE id=@sale",conn,tx)){
          check.Parameters.AddWithValue("@sale",sale);var current=check.ExecuteScalar();
          if(current==null||current==DBNull.Value)throw new Exception("Venda não encontrada.");
          if(Convert.ToDecimal(current)+lineTotal<0m)throw new Exception("O desconto deixaria o total negativo.");
         }
         using(var cmd=new SQLiteCommand(
          "INSERT INTO sale_items (sale_id,product_id,barcode,name,quantity,unit_price,unit_cost,total) "+
          "VALUES (@sale,@product,@barcode,@name,@qty,@price,@cost,@total)",conn,tx)){
          cmd.Parameters.AddWithValue("@sale",sale);
          cmd.Parameters.AddWithValue("@product",Convert.ToInt64(product["id"]));
          cmd.Parameters.AddWithValue("@barcode",Convert.ToString(product["barcode"]));
          cmd.Parameters.AddWithValue("@name",Convert.ToString(product["name"]));
          cmd.Parameters.AddWithValue("@qty",qty);
          cmd.Parameters.AddWithValue("@price",unitPrice);
          cmd.Parameters.AddWithValue("@cost",unitCost);
          cmd.Parameters.AddWithValue("@total",lineTotal);
          if(cmd.ExecuteNonQuery()!=1)throw new Exception("Falha ao inserir produto.");
         }
         using(var cmd=new SQLiteCommand(@"UPDATE sales SET
          subtotal=(SELECT COALESCE(SUM(total),0) FROM sale_items WHERE sale_id=@sale),
          gross_total=(SELECT COALESCE(SUM(total),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0),
          total_cost=(SELECT COALESCE(SUM(quantity*unit_cost),0) FROM sale_items WHERE sale_id=@sale),
          net_profit=(SELECT COALESCE(SUM(total-quantity*unit_cost),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0)-COALESCE(machine_fee,0),
          profit_reserve_10=MAX(0,((SELECT COALESCE(SUM(total-quantity*unit_cost),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0)-COALESCE(machine_fee,0))*0.1)
          WHERE id=@sale",conn,tx)){
          cmd.Parameters.AddWithValue("@sale",sale);
          if(cmd.ExecuteNonQuery()!=1)throw new Exception("Venda não encontrada.");
         }
         WriteAudit(conn,tx,sale,"INSERIR_ITEM",
          "Inclusão posterior em venda finalizada",
          "produto="+Convert.ToString(product["name"])+"; quantidade="+qty+
          "; preco="+unitPrice+"; total_item="+lineTotal);
         tx.Commit();
        }
       }

    return true;
   }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Produto não inserido");return false;}
  }
  void ChangeProduct(){
   if(credit)return;
   try{
    long sale=SelectedSale();
    var saleInfo=Query("SELECT gross_total,COALESCE(discount_total,0) AS discount_total "+
     "FROM sales WHERE id=@id","@id",sale);
    if(saleInfo.Rows.Count==0)throw new Exception("Venda não encontrada.");
    decimal discount=Convert.ToDecimal(saleInfo.Rows[0]["discount_total"]);
    var saleItems=Query("SELECT id AS item_id,product_id,barcode AS codigo,"+
     "name AS produto,quantity AS quantidade,unit_price AS preco,"+
     "unit_cost,total AS valor FROM sale_items WHERE sale_id=@id ORDER BY id","@id",sale);
    if(saleItems.Rows.Count==0)throw new Exception("Esta venda não possui produtos.");
    decimal subtotal=0m;
    foreach(DataRow r in saleItems.Rows)subtotal+=Convert.ToDecimal(r["valor"]);
    long initiallySelected=detailItemId;
    if(initiallySelected==0&&details.CurrentRow!=null&&details.Columns.Contains("item_id"))
     initiallySelected=Convert.ToInt64(details.CurrentRow.Cells["item_id"].Value);

    using(var dialog=new StyledDialogForm{Name="amzgChangeProductDialog",
     Text="Alterar produtos da venda #"+sale,StartPosition=FormStartPosition.CenterParent,
     Width=900,Height=645,MinimumSize=new Size(710,545),
     BackColor=Color.FromArgb(245,249,254),
     Font=new Font("Segoe UI",9.4f),FormBorderStyle=FormBorderStyle.Sizable,
     MaximizeBox=false}){
     var screen=Screen.FromControl(this).WorkingArea;
     dialog.Size=new Size(Math.Min(dialog.Width,screen.Width-18),
      Math.Min(dialog.Height,screen.Height-18));
     var page=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,
      Padding=new Padding(12),Margin=Padding.Empty};
     page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f));
     page.RowStyles.Add(new RowStyle(SizeType.Absolute,60f));
     page.RowStyles.Add(new RowStyle(SizeType.Absolute,39f));
     page.RowStyles.Add(new RowStyle(SizeType.Percent,100f));
     page.RowStyles.Add(new RowStyle(SizeType.Absolute,53f));
     page.RowStyles.Add(new RowStyle(SizeType.Absolute,65f));
     page.RowStyles.Add(new RowStyle(SizeType.Absolute,105f));
     var heading=new Label{Name="amzgSaleEditTitle",
      Text="PRODUTOS DA VENDA  #"+sale,
      Dock=DockStyle.Fill,Font=new Font("Segoe UI",16f,FontStyle.Bold),
      BackColor=Color.FromArgb(15,61,136),ForeColor=Color.White,
      TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(13,0,0,0)};
     page.Controls.Add(heading,0,0);
     var guide=new Label{Name="amzgSaleEditInstruction",
      Text="1. Selecione um produto desta venda.  2. Altere quantidade/preço, procure substituto ou retire o item.",
      Dock=DockStyle.Fill,Font=new Font("Segoe UI",9.3f),
      ForeColor=Color.FromArgb(41,76,130),
      TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
     page.Controls.Add(guide,0,1);

     var soldGrid=new DataGridView{Name="amzgSaleEditSaleItems",
      Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
      AllowUserToDeleteRows=false,RowHeadersVisible=false,MultiSelect=false,
      SelectionMode=DataGridViewSelectionMode.FullRowSelect,
      BackgroundColor=Color.White,BorderStyle=BorderStyle.FixedSingle,
      AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
      ScrollBars=ScrollBars.Both,RowTemplate={Height=32},
      EnableHeadersVisualStyles=false,ColumnHeadersHeight=38,
      ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
      Margin=new Padding(0,0,0,5)};
     soldGrid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(16,69,149);
     soldGrid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
     soldGrid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);
     soldGrid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(239,246,253);
     soldGrid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(37,106,195);
     soldGrid.DefaultCellStyle.SelectionForeColor=Color.White;
     // Gerar as colunas antes de acessar por nome, mesmo com a janela ainda oculta.
     soldGrid.BindingContext=new BindingContext();
     soldGrid.DataSource=saleItems;
     if(!soldGrid.Columns.Contains("codigo")||!soldGrid.Columns.Contains("produto"))
      throw new Exception("As colunas dos produtos vendidos nao foram criadas.");
     foreach(DataGridViewColumn column in soldGrid.Columns)
      column.Visible=column.Name=="codigo"||column.Name=="produto"||
       column.Name=="quantidade"||column.Name=="preco"||column.Name=="valor";
     soldGrid.Columns["codigo"].HeaderText="Código";
     soldGrid.Columns["codigo"].FillWeight=95;
     soldGrid.Columns["produto"].HeaderText="Produto vendido";
     soldGrid.Columns["produto"].FillWeight=265;
     soldGrid.Columns["quantidade"].HeaderText="Qtd.";
     soldGrid.Columns["quantidade"].FillWeight=57;
     soldGrid.Columns["quantidade"].DefaultCellStyle.Format="N3";
     soldGrid.Columns["preco"].HeaderText="Preço (R$)";
     soldGrid.Columns["preco"].FillWeight=94;
     soldGrid.Columns["preco"].DefaultCellStyle.Format="N2";
     soldGrid.Columns["valor"].HeaderText="Total (R$)";
     soldGrid.Columns["valor"].FillWeight=94;
     soldGrid.Columns["valor"].DefaultCellStyle.Format="N2";
     page.Controls.Add(soldGrid,0,2);

     var tools=new TableLayoutPanel{Name="amzgSaleEditActions",
      Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Padding=Padding.Empty};
     tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34f));
     tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33f));
     tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33f));
     var replace=SalesButton("amzgSaleEditFind","Buscar substituto",salesBlue);
     var remove=SalesButton("amzgSaleEditRemove","Retirar da venda",
      Color.FromArgb(185,39,60));
     var addProduct=SalesButton("amzgSaleEditAdd","Inserir produto",Color.FromArgb(16,119,82));
     replace.Margin=new Padding(0,5,6,5);
     remove.Margin=new Padding(0,5,6,5);
     tools.Controls.Add(replace,0,0);tools.Controls.Add(remove,1,0);
     tools.Controls.Add(addProduct,2,0);
     page.Controls.Add(tools,0,3);

     var fields=new TableLayoutPanel{Name="amzgSaleEditFields",
      Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,
      BackColor=Color.FromArgb(231,240,251),
      Padding=new Padding(10,4,10,4),Margin=Padding.Empty};
     fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,23f));
     fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,24f));
     fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,53f));
     fields.RowStyles.Add(new RowStyle(SizeType.Absolute,23f));
     fields.RowStyles.Add(new RowStyle(SizeType.Percent,100f));
     fields.Controls.Add(new Label{Text="Quantidade",Dock=DockStyle.Fill,
      Font=new Font("Segoe UI",9f,FontStyle.Bold)},0,0);
     fields.Controls.Add(new Label{Text="Preço unitário (R$)",Dock=DockStyle.Fill,
      Font=new Font("Segoe UI",9f,FontStyle.Bold)},1,0);
     fields.Controls.Add(new Label{Text="Produto selecionado / substituto",Dock=DockStyle.Fill,
      Font=new Font("Segoe UI",9f,FontStyle.Bold)},2,0);
     var quantity=new NumericUpDown{Name="amzgSaleEditQty",
      DecimalPlaces=3,Increment=0.001m,Minimum=0.001m,
      Maximum=1000000m,ThousandsSeparator=true,Dock=DockStyle.Fill,
      Margin=new Padding(0,0,15,0)};
     var price=new NumericUpDown{Name="amzgSaleEditPrice",
      DecimalPlaces=2,Minimum=0,Maximum=1000000m,
      ThousandsSeparator=true,Dock=DockStyle.Fill,
      Margin=new Padding(0,0,15,0)};
     var choice=new Label{Name="amzgSaleEditSelected",
      Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
      ForeColor=Color.FromArgb(15,66,143),
      Font=new Font("Segoe UI",9.6f,FontStyle.Bold),AutoEllipsis=true};
     fields.Controls.Add(quantity,0,1);fields.Controls.Add(price,1,1);
     fields.Controls.Add(choice,2,1);
     page.Controls.Add(fields,0,4);

     var footer=new TableLayoutPanel{Name="amzgSaleEditFooter",
      Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,
      Padding=new Padding(3,4,3,3),Margin=Padding.Empty};
     footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,53f));
     footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20f));
     footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,27f));
     footer.RowStyles.Add(new RowStyle(SizeType.Absolute,45f));
     footer.RowStyles.Add(new RowStyle(SizeType.Percent,100f));
     var totalCaption=new Label{Name="amzgSaleEditTotalCaption",
      Text="TOTAL DESTA VENDA APÓS ALTERAÇÃO",
      Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
      Font=new Font("Segoe UI",10f,FontStyle.Bold),
      ForeColor=Color.FromArgb(18,58,118)};
     var totalValue=new Label{Name="amzgSaleEditTotal",
      Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight,
      Font=new Font("Segoe UI",19f,FontStyle.Bold),
      ForeColor=Color.FromArgb(194,31,49),AutoEllipsis=true};
     footer.Controls.Add(totalCaption,0,0);footer.SetColumnSpan(totalCaption,2);
     footer.Controls.Add(totalValue,2,0);
     footer.Controls.Add(new Label{Text="Total individual da venda selecionada.",
      Dock=DockStyle.Fill,ForeColor=Color.FromArgb(77,96,124),
      Font=new Font("Segoe UI",8.4f),TextAlign=ContentAlignment.MiddleLeft},0,1);
     var cancel=new Button{Name="amzgSaleEditCancel",Dock=DockStyle.Fill,
      Text="Cancelar",DialogResult=DialogResult.Cancel,
      Font=new Font("Segoe UI",9.2f,FontStyle.Bold),
      FlatStyle=FlatStyle.Flat,BackColor=Color.White,
      ForeColor=Color.FromArgb(19,64,139),Margin=new Padding(2,1,5,1)};
     var save=SalesButton("amzgSaleEditSave","Salvar alteração",salesBlue);
     save.Margin=new Padding(2,1,0,1);
     footer.Controls.Add(cancel,1,1);footer.Controls.Add(save,2,1);
     page.Controls.Add(footer,0,5);
     dialog.CancelButton=cancel;
     dialog.Controls.Add(page);

     DataRow selected=null,replacement=null;
     bool changing=true;
     Action projected=()=>{
      if(selected==null){totalValue.Text="R$ "+(subtotal-discount).ToString("N2");return;}
      decimal previous=Convert.ToDecimal(selected["valor"]);
      decimal newAmount=decimal.Round(quantity.Value*price.Value,2);
      totalValue.Text="R$ "+(subtotal-previous+newAmount-discount).ToString("N2");
     };
     Action loadSelection=()=>{
      if(soldGrid.CurrentRow==null||soldGrid.CurrentRow.DataBoundItem==null)return;
      var view=soldGrid.CurrentRow.DataBoundItem as DataRowView;
      if(view==null)return;
      selected=view.Row;replacement=null;changing=true;
      try{
       quantity.Value=Math.Max(quantity.Minimum,
        Math.Min(quantity.Maximum,Convert.ToDecimal(selected["quantidade"])));
       price.Value=Math.Max(price.Minimum,
        Math.Min(price.Maximum,Convert.ToDecimal(selected["preco"])));
       choice.Text=Convert.ToString(selected["produto"]);
      }finally{changing=false;}
      projected();
     };
     // SelectionChanged pode ocorrer antes da atualizacao de CurrentRow.
     soldGrid.CurrentCellChanged+=(sender,args)=>{if(!changing)loadSelection();};
     quantity.ValueChanged+=(sender,args)=>{if(!changing)projected();};
     price.ValueChanged+=(sender,args)=>{if(!changing)projected();};
     replace.Click+=(sender,args)=>{
      if(selected==null){MessageBox.Show("Selecione um item desta venda.","Vendas");return;}
      var found=PickReplacementProduct(dialog);
      if(found==null)return;
      replacement=found;
      choice.Text="Substituir por: "+Convert.ToString(found["name"]);
      decimal value=found["price"]==DBNull.Value?0:Convert.ToDecimal(found["price"]);
      price.Value=Math.Max(price.Minimum,Math.Min(price.Maximum,value));
      projected();
     };
     addProduct.Click+=(sender,args)=>{
      if(InsertProductIntoSale(dialog,sale)){dialog.DialogResult=DialogResult.OK;dialog.Close();}
     };
     Action<bool> apply=(removeSelected)=>{
      if(selected==null)throw new Exception("Selecione o produto da venda.");
      long item=Convert.ToInt64(selected["item_id"]);
      decimal oldLine=Convert.ToDecimal(selected["valor"]);
      decimal newTotal=decimal.Round(quantity.Value*price.Value,2);
      decimal after=subtotal-oldLine+(removeSelected?0m:newTotal)-discount;
      if(after<0m)throw new Exception(
       "A alteração deixaria o valor da venda negativo. Confira o desconto.");
      if(removeSelected&&saleItems.Rows.Count<=1)
       throw new Exception("Para retirar o último item, use Excluir Venda.");
      using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{
       DataSource=db,FailIfMissing=true}.ToString())){
       conn.Open();
       using(var tx=conn.BeginTransaction()){
        var oldText="";int count=0;
        using(var cmd=new SQLiteCommand(
         "SELECT * FROM sale_items WHERE id=@item AND sale_id=@sale",conn,tx)){
         cmd.Parameters.AddWithValue("@item",item);cmd.Parameters.AddWithValue("@sale",sale);
         using(var reader=cmd.ExecuteReader()){
          if(!reader.Read())throw new Exception("Item da venda não encontrado.");
          for(int i=0;i<reader.FieldCount;i++)
           oldText+=reader.GetName(i)+"="+Convert.ToString(reader.GetValue(i))+"; ";
         }
        }
        if(removeSelected){
         using(var cmd=new SQLiteCommand(
          "DELETE FROM sale_items WHERE id=@item AND sale_id=@sale",conn,tx)){
          cmd.Parameters.AddWithValue("@item",item);cmd.Parameters.AddWithValue("@sale",sale);
          count=cmd.ExecuteNonQuery();
         }
        }else{
         long productId=replacement!=null?Convert.ToInt64(replacement["id"]):
          (selected["product_id"]==DBNull.Value?0:Convert.ToInt64(selected["product_id"]));
         string barcode=replacement!=null?Convert.ToString(replacement["barcode"]):
          Convert.ToString(selected["codigo"]);
         string productName=replacement!=null?Convert.ToString(replacement["name"]):
          Convert.ToString(selected["produto"]);
         decimal cost=replacement!=null?
          (replacement["cost"]==DBNull.Value?0m:Convert.ToDecimal(replacement["cost"])):
          (selected["unit_cost"]==DBNull.Value?0m:Convert.ToDecimal(selected["unit_cost"]));
         using(var cmd=new SQLiteCommand(
          "UPDATE sale_items SET product_id=@product,barcode=@barcode,name=@name,"+
          "quantity=@qty,unit_price=@price,unit_cost=@cost,total=@total "+
          "WHERE id=@item AND sale_id=@sale",conn,tx)){
          cmd.Parameters.AddWithValue("@product",productId>0?(object)productId:DBNull.Value);
          cmd.Parameters.AddWithValue("@barcode",barcode);
          cmd.Parameters.AddWithValue("@name",productName);
          cmd.Parameters.AddWithValue("@qty",quantity.Value);
          cmd.Parameters.AddWithValue("@price",price.Value);
          cmd.Parameters.AddWithValue("@cost",cost);
          cmd.Parameters.AddWithValue("@total",newTotal);
          cmd.Parameters.AddWithValue("@item",item);cmd.Parameters.AddWithValue("@sale",sale);
          count=cmd.ExecuteNonQuery();
         }
        }
        if(count!=1)throw new Exception("Não foi possível salvar o item desta venda.");
        using(var cmd=new SQLiteCommand(@"UPDATE sales SET
         subtotal=(SELECT COALESCE(SUM(total),0) FROM sale_items WHERE sale_id=@sale),
         gross_total=(SELECT COALESCE(SUM(total),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0),
         total_cost=(SELECT COALESCE(SUM(quantity*unit_cost),0) FROM sale_items WHERE sale_id=@sale),
         net_profit=(SELECT COALESCE(SUM(total-quantity*unit_cost),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0)-COALESCE(machine_fee,0),
         profit_reserve_10=MAX(0,((SELECT COALESCE(SUM(total-quantity*unit_cost),0) FROM sale_items WHERE sale_id=@sale)-COALESCE(discount_total,0)-COALESCE(machine_fee,0))*0.1)
         WHERE id=@sale",conn,tx)){
         cmd.Parameters.AddWithValue("@sale",sale);
         if(cmd.ExecuteNonQuery()!=1)throw new Exception("Venda não encontrada.");
        }
        WriteAudit(conn,tx,sale,(removeSelected?"RETIRAR_ITEM_":"ALTERAR_ITEM_")+item,
         oldText,removeSelected?"Item retirado; total_venda="+after.ToString("N2"):
         "item_id="+item+"; quantidade="+quantity.Value+"; preco="+price.Value+
         "; total_item="+newTotal+"; total_venda="+after.ToString("N2"));
        tx.Commit();
       }
      }
      dialog.DialogResult=DialogResult.OK;
      dialog.Close();
     };
     remove.Click+=(sender,args)=>{
      try{
       if(selected==null)throw new Exception("Selecione um produto vendido.");
       var oldLine=Convert.ToDecimal(selected["valor"]);
       totalValue.Text="R$ "+(subtotal-oldLine-discount).ToString("N2");
       var confirm=MessageBox.Show(dialog,
        "Retirar da venda o produto "+Convert.ToString(selected["produto"])+
        "?\nO valor da venda será recalculado e a exclusão ficará registrada.",
        "Confirmar retirada",MessageBoxButtons.YesNo,MessageBoxIcon.Question);
       if(confirm==DialogResult.Yes)apply(true);
       else projected();
      }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Retirar item");projected();}
     };
     save.Click+=(sender,args)=>{
      try{apply(false);}
      catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Alteração não salva");}
     };
     Action initializeSelection=()=>{
      changing=true;
      try{
       DataGridViewRow target=null;
       if(initiallySelected!=0)
        foreach(DataGridViewRow r in soldGrid.Rows)
         if(Convert.ToInt64(r.Cells["item_id"].Value)==initiallySelected){target=r;break;}
       if(target==null&&soldGrid.Rows.Count>0)target=soldGrid.Rows[0];
       if(target!=null){soldGrid.CurrentCell=target.Cells["produto"];target.Selected=true;}
      }finally{changing=false;}
      loadSelection();projected();
     };
     // A vinculacao do WinForms pode concluir apenas ao mostrar o modal.
     dialog.Shown+=(sender,args)=>initializeSelection();
     initializeSelection();
     if(dialog.ShowDialog(detailOwner??this)==DialogResult.OK){
      LoadMaster();
      // Selecao da mesma venda apos atualizacao dos totais agregados.
      foreach(DataGridViewRow row in master.Rows)
       if(Convert.ToInt64(row.Cells["venda"].Value)==sale){
        master.CurrentCell=row.Cells["cliente"];break;
       }
      LoadDetails();
      MessageBox.Show("Venda atualizada com auditoria. Totais da venda, dia e mês recalculados. "+
       "Confira o pagamento caso tenha mudado o valor. O estoque não foi movimentado.",
       "Vendas");
     }
    }
   }catch(Exception ex){
    if(string.Equals(Environment.GetEnvironmentVariable("CI"),"true",StringComparison.OrdinalIgnoreCase))
     Console.Error.WriteLine("AMZG_UI_TEST_CHANGE_PRODUCT: "+ex.ToString());
    MessageBox.Show(ex.Message,"Alterar produto da venda");
   }
  }

  // Pesquisar no catalogo apenas DEPOIS de selecionar um produto vendido.
  // Busca inteligente: sem diferenca entre maiusculas, acentos ou ordem das
  // palavras. Nao altera o cadastro, apenas devolve o substituto escolhido.
  DataRow PickReplacementProduct(Form owner,bool inserting=false){
   var catalog=Query("SELECT id,barcode,name,price,cost FROM products "+
    "ORDER BY name COLLATE NOCASE,id");
   using(var dialog=new StyledDialogForm{Name="amzgSaleReplacePicker",
    Text=inserting?"Buscar produto para inserir":"Buscar produto substituto",StartPosition=FormStartPosition.CenterParent,
    Width=780,Height=545,MinimumSize=new Size(600,410),
    BackColor=Color.FromArgb(244,249,254),
    Font=new Font("Segoe UI",9.3f)}){
    var screen=Screen.FromControl(owner).WorkingArea;
    dialog.Size=new Size(Math.Min(dialog.Width,screen.Width-18),
     Math.Min(dialog.Height,screen.Height-18));
    var frame=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,
     RowCount=4,Padding=new Padding(10)};
    frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f));
    frame.RowStyles.Add(new RowStyle(SizeType.Absolute,49f));
    frame.RowStyles.Add(new RowStyle(SizeType.Absolute,52f));
    frame.RowStyles.Add(new RowStyle(SizeType.Percent,100f));
    frame.RowStyles.Add(new RowStyle(SizeType.Absolute,53f));
    frame.Controls.Add(new Label{Name="amzgSaleReplaceTitle",
     Text=inserting?"BUSCAR PRODUTO PARA INSERIR":"BUSCAR PRODUTO PARA SUBSTITUIR",
     Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
     BackColor=Color.FromArgb(16,66,147),ForeColor=Color.White,
     Padding=new Padding(14,0,0,0),
     Font=new Font("Segoe UI",14f,FontStyle.Bold)},0,0);
    var input=new TextBox{Name="amzgSaleReplaceSearch",Dock=DockStyle.Fill,
     Font=new Font("Segoe UI",12.3f),
     Margin=new Padding(4,11,4,7)};
    frame.Controls.Add(input,0,1);
    var list=new DataGridView{Name="amzgSaleReplaceResults",
     Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
     AllowUserToDeleteRows=false,RowHeadersVisible=false,
     SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,
     AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
     BackgroundColor=Color.White,BorderStyle=BorderStyle.FixedSingle,
     ScrollBars=ScrollBars.Both,ColumnHeadersHeight=36,
     EnableHeadersVisualStyles=false,RowTemplate={Height=31}};
    list.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(18,70,153);
    list.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
    list.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9.3f,FontStyle.Bold);
    list.BindingContext=new BindingContext();
    list.DataSource=catalog;
    if(!list.Columns.Contains("name"))
     throw new Exception("A lista de produtos substitutos nao foi criada.");
    list.Columns["id"].Visible=false;
    list.Columns["cost"].Visible=false;
    list.Columns["barcode"].HeaderText="Código";
    list.Columns["barcode"].FillWeight=82;
    list.Columns["name"].HeaderText="Descrição";
    list.Columns["name"].FillWeight=240;
    list.Columns["price"].HeaderText="Preço (R$)";
    list.Columns["price"].FillWeight=88;
    list.Columns["price"].DefaultCellStyle.Format="N2";
    frame.Controls.Add(list,0,2);
    var actions=new TableLayoutPanel{Dock=DockStyle.Fill,
     ColumnCount=3,RowCount=1};
    actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55f));
    actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,19f));
    actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,26f));
    var resultCount=new Label{Dock=DockStyle.Fill,
     Text="Digite nome ou código para filtrar.",
     ForeColor=Color.FromArgb(39,73,125),
     TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    var back=new Button{Text="Voltar",Dock=DockStyle.Fill,
     DialogResult=DialogResult.Cancel,
     FlatStyle=FlatStyle.Flat,BackColor=Color.White,
     ForeColor=Color.FromArgb(24,70,151)};
    var use=SalesButton("amzgSaleReplaceUse","Usar substituto",salesBlue);
    use.Margin=new Padding(2,4,0,4);
    actions.Controls.Add(resultCount,0,0);
    actions.Controls.Add(back,1,0);actions.Controls.Add(use,2,0);
    frame.Controls.Add(actions,0,3);
    dialog.Controls.Add(frame);dialog.CancelButton=back;
    DataRow chosen=null;
    Action filter=()=>{
     string q=NormalizeSaleProductSearch(input.Text);
     var words=q.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
     var matches=catalog.Rows.Cast<DataRow>().Where(row=>{
      string text=NormalizeSaleProductSearch(Convert.ToString(row["name"])+" "+
       Convert.ToString(row["barcode"]));
      return words.All(word=>text.Contains(word));
     }).OrderByDescending(row=>NormalizeSaleProductSearch(
       Convert.ToString(row["name"])).StartsWith(q))
      .ThenBy(row=>Convert.ToString(row["name"])).Take(500).ToList();
     var output=catalog.Clone();
     foreach(var row in matches)output.ImportRow(row);
     list.DataSource=output;
     if(list.Columns.Contains("id"))list.Columns["id"].Visible=false;
     if(list.Columns.Contains("cost"))list.Columns["cost"].Visible=false;
     resultCount.Text=matches.Count.ToString()+" resultado(s)"+(matches.Count==500?" (primeiros 500)":"");
    };
    var timer=new System.Windows.Forms.Timer{Interval=180};
    timer.Tick+=(sender,args)=>{timer.Stop();filter();};
    input.TextChanged+=(sender,args)=>{timer.Stop();timer.Start();};
    Action select=()=>{
     var view=list.CurrentRow==null?null:list.CurrentRow.DataBoundItem as DataRowView;
     if(view==null)return;
     chosen=view.Row;dialog.DialogResult=DialogResult.OK;dialog.Close();
    };
    use.Click+=(sender,args)=>select();
    list.CellDoubleClick+=(sender,args)=>{if(args.RowIndex>=0)select();};
    dialog.Shown+=(sender,args)=>{input.Focus();};
    try{
     filter();
     dialog.ShowDialog(owner);
    }finally{timer.Stop();timer.Dispose();}
    return chosen;
   }
  }

  static string NormalizeSaleProductSearch(string value){
   if(string.IsNullOrEmpty(value))return "";
   var src=value.Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant();
   var output=new System.Text.StringBuilder(src.Length);
   foreach(char c in src){
    if(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)==
     System.Globalization.UnicodeCategory.NonSpacingMark)continue;
    if(char.IsLetterOrDigit(c))output.Append(c);
    else if(output.Length>0&&output[output.Length-1]!=' ')output.Append(' ');
   }
   return output.ToString().Trim();
  }

  void SearchSale(){
   long input;
   if(!long.TryParse(saleSearch.Text.Trim(),out input)||input<=0){
    MessageBox.Show("Informe um número de venda válido.","Vendas");return;
   }
   try{
    // O número exibido na lista é a ordem cronológica, não o ID interno.
    long found=0,order=0;
    var positions=Query("SELECT id FROM sales ORDER BY datetime(created_at),id");
    foreach(DataRow row in positions.Rows){
     order++;
     if(order==input){found=Convert.ToInt64(row["id"]);break;}
    }
    // Compatibilidade com buscas antigas feitas diretamente pelo ID.
    if(found==0)found=input;
    loadingMaster=true;
    try{
     var rows=Query(SalesWithDailyTotalsSql()+" WHERE s.id=@id","@id",found);
     PrepareSalesList(rows);
     master.DataSource=rows;
     ConfigureSalesColumns();
    }finally{loadingMaster=false;}
    LoadDetails();
    if(((DataTable)master.DataSource).Rows.Count==0){
     var label=Controls.Find("amzgSalesListTitle",true).FirstOrDefault() as Label;
     if(label!=null)label.Text="  Venda não encontrada";
     details.DataSource=null;
    }else{
     var label=Controls.Find("amzgSalesListTitle",true).FirstOrDefault() as Label;
     if(label!=null)label.Text="  Resultado da busca • venda nº "+input;
     summary.Text="Consulta individual: venda nº "+input;
    }
   }catch(Exception ex){MessageBox.Show(ex.Message,"Erro na busca");}
  }
  static string Csv(object value){
   string s=Convert.ToString(value??"").Replace("\"","\"\"");
   return "\""+s+"\"";
  }
  void ExportSale(){
   try{
    long id=SelectedSale();
    var dt=Query("SELECT barcode AS codigo,name AS produto,quantity AS quantidade,unit_price AS preco,total AS valor FROM sale_items WHERE sale_id=@id ORDER BY id","@id",id);
    using(var dialog=new SaveFileDialog {Title="Exportar itens da venda",FileName="venda-"+id+".csv",Filter="CSV (*.csv)|*.csv"}){
     if(dialog.ShowDialog(detailOwner??this)!=DialogResult.OK)return;
     using(var writer=new StreamWriter(dialog.FileName,false,new UTF8Encoding(true))){
      writer.WriteLine("codigo;produto;quantidade;preco;valor");
      foreach(DataRow row in dt.Rows){
       for(int i=0;i<dt.Columns.Count;i++){if(i>0)writer.Write(";");writer.Write(Csv(row[i]));}
       writer.WriteLine();
      }
     }
    }
    MessageBox.Show("Itens exportados. Nenhum dado do banco foi alterado.");
   }catch(Exception ex){MessageBox.Show(ex.Message,"Erro ao exportar");}
  }
  bool loadingDetails=false;
  void LoadDetails(){
   if(!credit||loadingMaster||loadingDetails||IsDisposed||Disposing)return;
   loadingDetails=true;
   try{
    string key=credit?"cliente":"venda";
    // A seleção do WinForms pode mudar enquanto o DataSource é substituído.
    DataRowView view=master.CurrentRow==null?null:master.CurrentRow.DataBoundItem as DataRowView;
    if(view==null||view.Row==null||!view.Row.Table.Columns.Contains(key)){
     details.DataSource=null;
     if(!credit){saleInfo.Text="Selecione uma venda";saleTotal.Text="R$ 0,00";heading.Text="  DETALHES DA VENDA";}
     return;
    }
    object selected=view.Row[key];
    if(selected==null||selected==DBNull.Value){details.DataSource=null;return;}
    DataTable result;
    string title;
    if(credit){
     string name=Convert.ToString(selected);
     result=Query("SELECT s.id AS venda,s.created_at AS data,s.gross_total AS valor,COALESCE((SELECT SUM(cp.amount) FROM credit_payments cp WHERE cp.sale_id=s.id),0) AS recebido,s.gross_total-COALESCE((SELECT SUM(cp.amount) FROM credit_payments cp WHERE cp.sale_id=s.id),0) AS saldo FROM sales s WHERE UPPER(COALESCE(s.payment_method,'')) LIKE '%FIADO%' AND COALESCE(NULLIF(TRIM(s.customer_name),''),'SEM CLIENTE')=@name ORDER BY datetime(s.created_at) ASC,s.id ASC","@name",name);
     decimal balance=0;
     foreach(DataRow r in result.Rows){
      if(r["saldo"]!=null&&r["saldo"]!=DBNull.Value)balance+=Convert.ToDecimal(r["saldo"]);
     }
     decimal totalReceipts;
     using(var account=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=db,ReadOnly=true,FailIfMissing=true}.ToString())){
      account.Open();
      totalReceipts=FiadoAccountLedger.Received(account,null,name);
     }
     title="FIADO | "+name+" | Saldo: R$ "+Math.Max(0m,balance-totalReceipts).ToString("N2")+
      " | Recebido no total: R$ "+totalReceipts.ToString("N2");
    }else{
     result=Query("SELECT id AS item_id,barcode AS codigo,name AS produto,quantity AS quantidade,unit_price AS preco,total AS valor FROM sale_items WHERE sale_id=@id ORDER BY id","@id",selected);
     var info=Query("SELECT customer_name,created_at,payment_method,gross_total FROM sales WHERE id=@id","@id",selected);
     string ordinal=master.CurrentRow!=null&&master.Columns.Contains("Ordem cronológica")?
      Convert.ToString(master.CurrentRow.Cells["Ordem cronológica"].Value):Convert.ToString(selected);
     title="  DETALHES DA VENDA  #"+ordinal;
     if(info.Rows.Count>0){
      var sale=info.Rows[0];
      saleInfo.Text=Convert.ToString(sale["customer_name"])+Environment.NewLine+
       Convert.ToString(sale["created_at"])+Environment.NewLine+
       Convert.ToString(sale["payment_method"]);
      saleTotal.Text="R$ "+Convert.ToDecimal(sale["gross_total"]).ToString("N2");
      DisplayDayTotal(Convert.ToString(sale["created_at"]));
     }else{
      saleInfo.Text="Venda não encontrada";saleTotal.Text="R$ 0,00";
     }
    }
    if(!IsDisposed&&!details.IsDisposed){
     details.DataSource=result;
     heading.Text=title;
     if(!credit){
      foreach(DataGridViewColumn col in details.Columns){
       col.Visible=col.Name=="produto"||col.Name=="quantidade"||
        col.Name=="preco"||col.Name=="valor";
      }
      details.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
      var product=details.Columns["produto"];
      product.HeaderText="Produto";product.DisplayIndex=0;
      product.FillWeight=230;product.MinimumWidth=160;
      var qty=details.Columns["quantidade"];
      qty.HeaderText="Qtd.";qty.DisplayIndex=1;qty.FillWeight=55;qty.MinimumWidth=55;
      qty.DefaultCellStyle.Format="N3";
      var price=details.Columns["preco"];
      price.HeaderText="Valor Unit. (R$)";price.DisplayIndex=2;
      price.FillWeight=98;price.MinimumWidth=85;
      price.DefaultCellStyle.Format="N2";
      var total=details.Columns["valor"];
      total.HeaderText="Total (R$)";total.DisplayIndex=3;
      total.FillWeight=98;total.MinimumWidth=85;
      total.DefaultCellStyle.Format="N2";
      total.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
     }
    }
   }catch(Exception ex){
    if(!details.IsDisposed)details.DataSource=null;
    // Mostrar a origem do erro, se ainda houver outra condição não prevista.
    MessageBox.Show("Não foi possível consultar os detalhes."+Environment.NewLine+ex.ToString(),"Erro ao consultar detalhes",MessageBoxButtons.OK,MessageBoxIcon.Error);
   }finally{loadingDetails=false;}
  }
 }
}
