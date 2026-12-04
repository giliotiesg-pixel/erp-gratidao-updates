using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Security.Cryptography;

namespace ArmazemGratidao {
 public sealed class PdvForm : StyledDialogForm {
  sealed class Item {public long Id;public string Barcode,InternalCode,Name;public decimal Qty,Price,Cost,LineDiscount;public bool SoldByWeight;public string Unit="UN";public decimal Gross {get{return Math.Round(Qty*Price,2,MidpointRounding.AwayFromZero);}} public decimal Total {get{return Math.Max(0,Gross-LineDiscount);}}}
  readonly string db;
  bool finishingSale=false;
  bool paymentPreselected=false;
  long lastReceiptSaleId=0;
  string lastReceiptClient="";
  decimal lastReceiptTotal=0m;
  readonly Label saleStats=new Label();
  decimal discountValue=0m;
  bool discountPercent=false;
  string discountReason="";
  readonly bool manualEntry;
  DateTime? retroSaleDate;
  bool retroSaleExactTime;
  Button saleDateButton;
  internal Button CreateSaleDateButton(){
   saleDateButton=new Button{Name="amzgPdvSaleDate",Dock=DockStyle.Right,Width=224,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",9f,FontStyle.Bold),ForeColor=Color.White,UseVisualStyleBackColor=false};
   saleDateButton.FlatAppearance.BorderSize=0;
   saleDateButton.Click+=(sender,args)=>ChooseSaleDate();
   UpdateSaleDateButton();return saleDateButton;
  }
  void UpdateSaleDateButton(){
   if(saleDateButton==null||saleDateButton.IsDisposed)return;
   saleDateButton.Text=retroSaleDate.HasValue?"Retroativa: "+retroSaleDate.Value.ToString(retroSaleExactTime?"dd/MM/yyyy HH:mm":"dd/MM/yyyy"):"Data da venda: Hoje";
   saleDateButton.BackColor=retroSaleDate.HasValue?Color.FromArgb(180,28,45):Color.FromArgb(27,84,157);
  }
  void ResetSaleDate(){retroSaleDate=null;retroSaleExactTime=false;UpdateSaleDateButton();}
  static DateTime ResolveSaleDate(DateTime now,DateTime? selected,bool exactTime){
   if(!selected.HasValue)return now;
   DateTime value=exactTime?selected.Value:selected.Value.Date+now.TimeOfDay;
   if(value>now)throw new InvalidOperationException("A data ou horário da venda não pode estar no futuro.");
   return value;
  }
  void ChooseSaleDate(){
   if(manualEntry||finishingSale)return;
   using(var dialog=new StyledDialogForm{Name="amzgPdvSaleDateDialog",Text="Data da venda",Width=510,Height=338,MinimumSize=new Size(480,315),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.FromArgb(242,247,253)}){
    var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=6,Padding=new Padding(12)};
    body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));
    foreach(int h in new[]{41,35,41,41,48})body.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
    body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    var header=new Label{Dock=DockStyle.Fill,Text="REGISTRAR VENDA EM OUTRA DATA",TextAlign=ContentAlignment.MiddleCenter,BackColor=Color.FromArgb(19,65,136),ForeColor=Color.White,Font=new Font("Segoe UI",11f,FontStyle.Bold)};
    body.Controls.Add(header,0,0);body.SetColumnSpan(header,2);
    var today=new RadioButton{Name="amzgPdvDateToday",Text="Venda de hoje (automática)",Dock=DockStyle.Fill,Checked=!retroSaleDate.HasValue};
    var old=new RadioButton{Name="amzgPdvDateRetro",Text="Escolher outra data",Dock=DockStyle.Fill,Checked=retroSaleDate.HasValue};
    body.Controls.Add(today,0,1);body.Controls.Add(old,1,1);
    DateTime now=DateTime.Now,initial=retroSaleDate??now.AddDays(-1);
    var date=new DateTimePicker{Name="amzgPdvRetroDate",Dock=DockStyle.Fill,Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy",MaxDate=now.Date,Value=initial.Date,Margin=new Padding(3,7,3,3)};
    body.Controls.Add(new Label{Text="Data original da venda",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,2);body.Controls.Add(date,1,2);
    var exact=new CheckBox{Name="amzgPdvRetroExactTime",Text="Informar horário original",Dock=DockStyle.Fill,Checked=retroSaleExactTime};
    var time=new DateTimePicker{Name="amzgPdvRetroTime",Dock=DockStyle.Fill,Format=DateTimePickerFormat.Custom,CustomFormat="HH:mm:ss",ShowUpDown=true,Value=initial,Margin=new Padding(3,7,3,3)};
    body.Controls.Add(exact,0,3);body.Controls.Add(time,1,3);
    var note=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(20,65,130)};
    body.Controls.Add(note,0,4);body.SetColumnSpan(note,2);
    var cancel=new Button{Text="Cancelar",Dock=DockStyle.Fill,DialogResult=DialogResult.Cancel,Margin=new Padding(4)};
    var save=new Button{Name="amzgPdvRetroApply",Text="Aplicar à venda atual",Dock=DockStyle.Fill,Margin=new Padding(4),BackColor=Color.FromArgb(19,80,155),ForeColor=Color.White,Font=new Font("Segoe UI",9f,FontStyle.Bold)};
    body.Controls.Add(cancel,0,5);body.Controls.Add(save,1,5);
    Action mode=()=>{date.Enabled=old.Checked;exact.Enabled=old.Checked;time.Enabled=old.Checked&&exact.Checked;note.Text=old.Checked?(exact.Checked?"A venda será registrada na data e hora informadas.":"Sem horário informado, será usada a hora da finalização."):"A data e hora serão obtidas automaticamente ao finalizar." ;};
    today.CheckedChanged+=(sender,args)=>mode();old.CheckedChanged+=(sender,args)=>mode();exact.CheckedChanged+=(sender,args)=>mode();mode();
    save.Click+=(sender,args)=>{
     try{
      if(today.Checked)ResetSaleDate();
      else{
       DateTime candidate=date.Value.Date+time.Value.TimeOfDay;
       ResolveSaleDate(DateTime.Now,candidate,exact.Checked);
       retroSaleDate=candidate;retroSaleExactTime=exact.Checked;UpdateSaleDateButton();
      }
      SaveDraft();dialog.DialogResult=DialogResult.OK;
     }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Data inválida",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    };
    dialog.Controls.Add(body);dialog.AcceptButton=save;dialog.CancelButton=cancel;dialog.ShowDialog(this);
   }
   code.Focus();
  }
  public bool IsManualEntry {get{return manualEntry;}}

  readonly DateTimePicker manualDate=new DateTimePicker {Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy HH:mm:ss",ShowUpDown=true,Width=220};

  readonly List<Item> cart=new List<Item>();
  readonly TextBox code=new TextBox {Width=260,Font=new Font("Segoe UI",14,FontStyle.Bold)};
  readonly NumericUpDown qty=new NumericUpDown {Minimum=0.001M,Maximum=999999,DecimalPlaces=3,Increment=1M,Value=1,Width=95};
  readonly ComboBox saleUnit=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=80};
  readonly DataGridView grid=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect};
  // Catálogo do estoque exibido dentro do PDV, separado do carrinho de vendas.
  readonly DataGridView stockView=new DataGridView{Dock=DockStyle.Fill,Visible=false,ReadOnly=true,
   AllowUserToAddRows=false,AllowUserToDeleteRows=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
   MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,
   ScrollBars=ScrollBars.Both,RowHeadersVisible=false,BackgroundColor=Color.White};
  readonly TextBox stockSearch=new TextBox{Width=185,Font=new Font("Segoe UI",10)};
  readonly Label stockHint=new Label{AutoSize=true,Padding=new Padding(8,8,0,0),ForeColor=Color.FromArgb(22,75,160)};
  bool stockViewOpen=false;
  readonly Label total=new Label {AutoSize=true,Font=new Font("Segoe UI",23,FontStyle.Bold),ForeColor=Color.FromArgb(175,25,45)};
  readonly Label discountLabel=new Label {AutoSize=true,Padding=new Padding(0,9,0,0)};
  readonly ComboBox discountMode=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=58};
  readonly NumericUpDown discountInput=new NumericUpDown {DecimalPlaces=2,Maximum=99999999,Width=92};
  readonly Label changeLabel=new Label {AutoSize=true,Font=new Font("Segoe UI",11,FontStyle.Bold),ForeColor=Color.FromArgb(22,75,160),Padding=new Padding(0,9,0,0)};
  readonly ComboBox payment=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=160};
  readonly TextBox customer=new TextBox {Width=205,ReadOnly=true,TabStop=false,Font=new Font("Segoe UI",11,FontStyle.Bold),BackColor=Color.White};
  readonly Timer lookupDelay=new Timer {Interval=250};
  readonly ListBox suggestions=new ListBox {Visible=false,Width=510,Height=190,Font=new Font("Segoe UI",10)};
  readonly Dictionary<int,string> suggestionCodes=new Dictionary<int,string>();
  bool suppressLookup=false;
  bool manualUnitChoice=false;
  bool draftReady=false;
  bool draftSaveWarned=false;
  // TextBox preserva a digitacao; NumericUpDown.Value so confirmava ao sair do campo.
  sealed class CashEntry : TextBox {
   public CashEntry(){TextAlign=HorizontalAlignment.Right;MaxLength=18;Text="0,00";}
   public decimal Minimum{get{return 0m;}}
   public decimal Maximum{get{return 99999999m;}}
   public bool TryValue(out decimal value){return TrySplitAmount(Text,out value);}
   public decimal Value {
    get{decimal value;return TryValue(out value)?value:0m;}
    set{Text=Math.Max(Minimum,Math.Min(Maximum,value)).ToString("N2",CultureInfo.GetCultureInfo("pt-BR"));}
   }
   public void FormatValue(){decimal value;if(TryValue(out value)&&!string.IsNullOrWhiteSpace(Text))Value=value;}
  }
  readonly CashEntry received=new CashEntry{Width=130};
  public PdvForm(string database):this(database,false){}
  public PdvForm(string database,bool manualMode) {
   manualEntry=manualMode;
   db=database;Text="Armazem Gratidao - PDV";Width=1280;Height=800;MinimumSize=new Size(720,490);BackColor=Color.FromArgb(246,249,253);
   grid.ScrollBars=ScrollBars.Both;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells;
   var working=Screen.FromControl(this).WorkingArea;Size=new Size(Math.Min(Width,working.Width),Math.Min(Height,working.Height));
   var header=new FlowLayoutPanel {Dock=DockStyle.Top,Height=62,Padding=new Padding(6,6,6,3),BackColor=Color.White,AutoScroll=true,WrapContents=false};
   FlowLayoutPanel rapidInventoryBar=manualEntry?new FlowLayoutPanel{Dock=DockStyle.Top,Height=48,Padding=new Padding(5,4,5,3),WrapContents=false,AutoScroll=true,BackColor=Color.FromArgb(229,242,255)}:null;
   if(manualEntry){
    Text="Armazem Gratidao - Lançamento rápido de vendas anotadas";
    // A data será conferida somente depois que todos os produtos forem lançados.
    manualDate.Value=DateTime.Now;
   }
   header.Controls.Add(new Label {Text="Código / Nome:",AutoSize=true,ForeColor=Color.Black,Padding=new Padding(0,9,0,0)});
   header.Controls.Add(code);header.Controls.Add(new Label {Text="Qtd:",AutoSize=true,ForeColor=Color.Black,Padding=new Padding(0,9,0,0)});header.Controls.Add(qty);
   saleUnit.Items.AddRange(new object[]{"UN","KG"});saleUnit.SelectedIndex=0;qty.DecimalPlaces=0;qty.Minimum=1m;
   saleUnit.SelectionChangeCommitted+=(s,e)=>manualUnitChoice=true;
   saleUnit.SelectedIndexChanged+=(s,e)=>{bool byKg=Convert.ToString(saleUnit.SelectedItem)=="KG";qty.Increment=byKg?0.001M:1M;qty.Minimum=byKg?0.001M:1M;qty.DecimalPlaces=byKg?3:0;if(!byKg&&qty.Value!=decimal.Truncate(qty.Value))qty.Value=decimal.Ceiling(qty.Value);};
   header.Controls.Add(new Label {Text="Unidade:",AutoSize=true,ForeColor=Color.Black,Padding=new Padding(0,9,0,0)});header.Controls.Add(saleUnit);
   var add=new Button {Text="ADICIONAR PRODUTO",Width=190,Height=40,Font=new Font("Segoe UI",10,FontStyle.Bold),BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};add.FlatAppearance.BorderSize=0;add.Click+=(s,e)=>AddProduct();header.Controls.Add(add);
   if(manualEntry){
    // Acesso independente ao catalogo completo, dentro da mesma tela do PDV.
    // O botao Editar Qtd./Preco mantem seu comportamento original do carrinho.
    var inventory=new Button{Text="TODOS OS PRODUTOS NO PDV",Width=235,Height=36,
     Font=new Font("Segoe UI",9,FontStyle.Bold),BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
    inventory.Click+=(s,e)=>ShowStockInPdv();
    var importNotes=new Button{Text="IMPORTAR VENDAS ANOTADAS",Width=235,Height=36,
     Font=new Font("Segoe UI",9,FontStyle.Bold),BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
    importNotes.Click+=(s,e)=>ImportNotebookSales();
    rapidInventoryBar.Controls.Add(importNotes);
    var refreshStock=new Button{Text="ATUALIZAR TELA",Width=145,Height=36,BackColor=Color.FromArgb(31,104,172),ForeColor=Color.White};
    refreshStock.Click+=(s,e)=>{if(stockViewOpen)LoadStockInPdv();else Render();};
    rapidInventoryBar.Controls.Add(refreshStock);
    rapidInventoryBar.Controls.Add(inventory);
    var back=new Button{Text="VOLTAR AOS ITENS DA VENDA",Width=228,Height=36,BackColor=Color.FromArgb(175,35,48),ForeColor=Color.White};
    back.Click+=(s,e)=>ShowSaleCart();
    rapidInventoryBar.Controls.Add(back);
    rapidInventoryBar.Controls.Add(new Label{Text="Buscar:",AutoSize=true,Padding=new Padding(7,10,0,0)});
    // Pesquisa de estoque grande: não executar SELECT a cada tecla pressionada.
    var stockSearchDelay=new System.Windows.Forms.Timer{Interval=280};
    stockSearchDelay.Tick+=(s,e)=>{stockSearchDelay.Stop();if(stockViewOpen&&!IsDisposed)LoadStockInPdv();};
    stockSearch.TextChanged+=(s,e)=>{stockSearchDelay.Stop();if(stockViewOpen)stockSearchDelay.Start();};
    FormClosed+=(s,e)=>{stockSearchDelay.Stop();stockSearchDelay.Dispose();};
    rapidInventoryBar.Controls.Add(stockSearch);
    rapidInventoryBar.Controls.Add(stockHint);
   }
   code.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Down&&suggestions.Visible&&suggestions.Items.Count>0){suggestions.Focus();suggestions.SelectedIndex=0;e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;lookupDelay.Stop();if(manualEntry&&suggestions.Visible&&suggestions.Items.Count>0){suggestions.SelectedIndex=0;ChooseSuggestion();}else{suggestions.Visible=false;AddProduct();}}};
   code.TextChanged+=(s,e)=>{lookupDelay.Stop();if(!suppressLookup)manualUnitChoice=false;if(!suppressLookup&&code.Text.Trim().Length>=(manualEntry?1:2))lookupDelay.Start();else suggestions.Visible=false;};
   lookupDelay.Tick+=(s,e)=>{lookupDelay.Stop();FindSuggestions();};
   suggestions.MouseClick+=(s,e)=>{int index=suggestions.IndexFromPoint(e.Location);if(e.Button==MouseButtons.Left&&index>=0){suggestions.SelectedIndex=index;ChooseSuggestion();}};
   suggestions.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;ChooseSuggestion();}else if(e.KeyCode==Keys.Escape){suggestions.Visible=false;code.Focus();}};
   var footer=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=132,Padding=new Padding(6,4,6,4),BackColor=Color.White,AutoScroll=true,WrapContents=true};
   // As formas permanecem disponíveis na janela de pagamento aberta ao finalizar.
   // O seletor fica apenas como estado interno, sem caixa antecipada no PDV.
   payment.Items.AddRange(PaymentFees.Methods.Cast<object>().Concat(new object[]{"FIADO","DIVIDIDO"}).ToArray());payment.SelectedIndex=0;
   // O nome do cliente fica no estado interno; so aparece na janela aberta pelo botao.
   customer.Text="Consumidor";
   footer.Controls.Add(new Label {Text="Cliente:",AutoSize=true,Padding=new Padding(0,9,0,0)});
   footer.Controls.Add(customer);
   var chooseCustomer=new Button {Text="CLIENTE / CADASTRAR",Width=170,Height=38,BackColor=Color.FromArgb(31,104,172),ForeColor=Color.White,Font=new Font("Segoe UI",9,FontStyle.Bold)};
   chooseCustomer.Click+=(s,e)=>ChooseCustomerInWindow();footer.Controls.Add(chooseCustomer);
   var openFiado=new Button{Text="FIADO",Width=170,Height=38,Font=new Font("Segoe UI",9,FontStyle.Bold)};
   openFiado.Click+=(s,e)=>OpenFiadoFromPdv();footer.Controls.Add(openFiado);
   footer.Controls.Add(new Label {Text="Recebido:",AutoSize=true,Padding=new Padding(0,9,0,0)});footer.Controls.Add(received);footer.Controls.Add(changeLabel);
   footer.SetFlowBreak(changeLabel,true);
   payment.SelectedIndexChanged+=(s,e)=>{UpdateChange();SaveDraft();};received.TextChanged+=(s,e)=>{UpdateChange();decimal valid;if(received.TryValue(out valid))SaveDraft();};
   received.Leave+=(s,e)=>received.FormatValue();
   customer.TextChanged+=(s,e)=>SaveDraft();manualDate.ValueChanged+=(s,e)=>SaveDraft();
   received.Enter+=(s,e)=>received.Select(0,received.Text.Length);
   var finish=new Button {Text="FINALIZAR VENDA",Height=38,Width=165,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",9,FontStyle.Bold)};finish.FlatAppearance.BorderSize=0;finish.Click+=(s,e)=>Finish();footer.Controls.Add(finish);
   var edit=new Button {Text="EDITAR QTD. / PREÇO",Width=170,Height=38,Font=new Font("Segoe UI",9,FontStyle.Bold)};edit.Click+=(s,e)=>ChooseEditAction();footer.Controls.Add(edit);
   var remove=new Button {Text="REMOVER ITEM",Width=125,Height=38,Font=new Font("Segoe UI",9,FontStyle.Bold)};remove.Click+=(s,e)=>RemoveSelected();footer.Controls.Add(remove);
   var clear=new Button {Text="EXCLUIR TODOS",Width=135,Height=38,Font=new Font("Segoe UI",9,FontStyle.Bold)};clear.Click+=(s,e)=>ClearCart();footer.Controls.Add(clear);
   footer.SetFlowBreak(clear,true);
   var otherPayments=new Button{Text="Outras Formas"};
   otherPayments.Click+=(sender,args)=>{if(!finishingSale&&cart.Count>0)paymentPreselected=ShowPaymentChoice();else if(cart.Count==0)MessageBox.Show("Adicione produtos à venda.");};
   var newSale=new Button{Text="Nova Venda"};newSale.Click+=(sender,args)=>StartNewSale();
   var whatsApp=new Button{Text="Enviar WhatsApp"};
   whatsApp.Click+=(sender,args)=>{
    if(lastReceiptSaleId<=0){MessageBox.Show("Finalize uma venda neste PDV para enviar o comprovante. Nenhuma venda em andamento será alterada.");return;}
    OfferSaleReceipt(lastReceiptSaleId,lastReceiptClient,lastReceiptTotal);
   };
   foreach(Control button in new Control[]{chooseCustomer,finish,edit,remove,clear})button.Margin=new Padding(4,3,4,3);
   discountLabel.Text="Desconto:";discountMode.Items.AddRange(new object[]{"R$","%"});discountMode.SelectedIndex=0;
   discountMode.SelectedIndexChanged+=(s,e)=>{discountPercent=discountMode.SelectedIndex==1;discountInput.Maximum=discountPercent?100:99999999;discountValue=discountInput.Value;Render();};
   discountInput.ValueChanged+=(s,e)=>{discountValue=discountInput.Value;Render();};
   footer.Controls.Add(discountLabel);footer.Controls.Add(discountMode);footer.Controls.Add(discountInput);footer.Controls.Add(total);
   var deleteColumn=new DataGridViewButtonColumn {Name="ExcluirItem",HeaderText="Cestinho",Text="🗑",UseColumnTextForButtonValue=true,Width=78,AutoSizeMode=DataGridViewAutoSizeColumnMode.None};
   grid.Columns.Add(deleteColumn);
   grid.CellContentClick+=(s,e)=>{
    if(e.RowIndex<0||e.ColumnIndex<0||grid.Columns[e.ColumnIndex].Name!="ExcluirItem")return;
    if(e.RowIndex>=cart.Count)return;
    string itemName=cart[e.RowIndex].Name;
    if(MessageBox.Show("Excluir do carrinho somente "+itemName+"?","Excluir produto",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){
     cart.RemoveAt(e.RowIndex);Render();
    }
   };
   grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>=0&&grid.Columns[e.ColumnIndex].Name!="ExcluirItem")EditSelected();};
   grid.Font=new Font("Segoe UI",10,FontStyle.Regular);grid.RowTemplate.Height=36;
   grid.BackgroundColor=Color.White;grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
   grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(22,75,160);grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
   grid.ColumnHeadersHeight=38;grid.RowHeadersVisible=false;grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(238,244,252);
   grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(40,100,170);grid.DefaultCellStyle.SelectionForeColor=Color.White;
   grid.CellFormatting+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>=0&&e.Value!=null){string name=grid.Columns[e.ColumnIndex].Name.ToLowerInvariant();if(name.Contains("descri")||name.Contains("nome")||name.Contains("name")){e.CellStyle.Alignment=DataGridViewContentAlignment.MiddleLeft;e.CellStyle.Padding=new Padding(7,4,7,4);}}};
   grid.DataBindingComplete+=(s,e)=>{foreach(DataGridViewColumn column in grid.Columns){if(column.Name.ToLowerInvariant().Contains("descri")||column.Name.ToLowerInvariant().Contains("nome")||column.Name.ToLowerInvariant().Contains("name")){column.MinimumWidth=260;column.FillWeight=240;column.DefaultCellStyle.WrapMode=DataGridViewTriState.True;}}grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;};
   var listArea=new Panel{Dock=DockStyle.Fill};
   listArea.Controls.Add(grid);
   listArea.Controls.Add(stockView);
   stockView.Font=new Font("Segoe UI",10);
   stockView.RowTemplate.Height=35;
   stockView.EnableHeadersVisualStyles=false;
   stockView.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(22,75,160);
   stockView.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
   stockView.ColumnHeadersHeight=38;
   stockView.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(238,244,252);
   stockView.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0)EditSelectedStockInPdv();};
   stockView.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;EditSelectedStockInPdv();}};
   Controls.Add(listArea);Controls.Add(footer);Controls.Add(header);
   if(rapidInventoryBar!=null)Controls.Add(rapidInventoryBar);
   suggestions.Name="pdvSuggestions";
   suggestions.Parent=this;
   if(manualEntry){lookupDelay.Interval=160;suggestions.Width=600;suggestions.Height=245;}
   // Mover os MESMOS controles e seus eventos para o layout aprovado na previa.
   PdvModernLayout.Apply(this,header,footer,listArea,rapidInventoryBar,
    code,qty,saleUnit,add,finish,edit,chooseCustomer,openFiado,remove,clear,
    otherPayments,newSale,whatsApp,saleStats,
    customer,received,changeLabel,discountLabel,discountMode,discountInput,total,
    grid,stockView,manualEntry);
   PositionSuggestions();
   LoadDraft();
   FormClosing+=(sender,args)=>SaveDraft();
   Render();code.Focus();
  }
  internal void RunWideMenu(string action){
   switch(action){
    case "Clientes":ChooseCustomerInWindow();break;
    case "Calculadora":CalculatorShortcut.Open();break;
    case "Editar Qtd. / Preço":EditSelected();break;
    case "Remover Item":RemoveSelected();break;
    case "Remover todos":case "Excluir Todos":ClearCart();break;
    case "Fiado":OpenFiadoFromPdv();break;
    case "Outras Formas":if(!finishingSale&&cart.Count>0)paymentPreselected=ShowPaymentChoice();else if(cart.Count==0)MessageBox.Show("Adicione produtos à venda.");break;
    case "Nova Venda":StartNewSale();break;
    case "Enviar WhatsApp":if(lastReceiptSaleId>0)OfferSaleReceipt(lastReceiptSaleId,lastReceiptClient,lastReceiptTotal);else MessageBox.Show("Finalize uma venda neste PDV para enviar o comprovante.");break;
   }
  }
  void OpenFiadoFromPdv(){
   if(finishingSale)return;
   if(!File.Exists(db)){MessageBox.Show(this,"Banco de dados não encontrado.","Fiado");return;}
   try{
    SaveDraft();
    var main=Application.OpenForms.OfType<MainForm>().FirstOrDefault(f=>!f.IsDisposed);
    if(main!=null){main.OpenFiadoFromPdv(this,db);return;}
    // Também funciona quando o PDV é aberto isoladamente.
    var existing=Application.OpenForms.OfType<FiadoClientesForm>().FirstOrDefault(f=>!f.IsDisposed);
    if(existing!=null){
     if(existing.WindowState==FormWindowState.Minimized)existing.WindowState=FormWindowState.Normal;
     existing.Show();existing.BringToFront();existing.Activate();return;
    }
    var window=new FiadoClientesForm(db);
    window.FormClosed+=(sender,args)=>{if(!IsDisposed){BringToFront();Activate();}};
    window.Show(this);
   }catch(Exception ex){MessageBox.Show(this,ex.Message,"Não foi possível abrir o Fiado",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  }
  SQLiteConnection Open() {var c=new SQLiteConnection(new SQLiteConnectionStringBuilder {DataSource=db,FailIfMissing=true}.ToString());c.Open();return c;}
  static decimal Dec(object o) {return Convert.ToDecimal(o,CultureInfo.InvariantCulture);}
  // A lista de clientes nao e carregada em caixa visivel do PDV.
  List<string> GetCustomerNames(){
   var names=new List<string>();
   var existing=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"Consumidor"};
   using(var connection=Open()){
    using(var cmd=new SQLiteCommand("SELECT DISTINCT TRIM(customer_name) FROM sales WHERE customer_name IS NOT NULL AND TRIM(customer_name)<>'' ORDER BY TRIM(customer_name) LIMIT 500",connection))
    using(var reader=cmd.ExecuteReader())while(reader.Read()){
     string name=Convert.ToString(reader[0]);
     if(!string.IsNullOrWhiteSpace(name) && existing.Add(name))names.Add(name);
    }
    using(var check=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='customers'",connection)){
     if(Convert.ToInt32(check.ExecuteScalar())>0){
      using(var cmd=new SQLiteCommand("SELECT DISTINCT TRIM(name) FROM customers WHERE name IS NOT NULL AND TRIM(name)<>'' ORDER BY TRIM(name) LIMIT 1000",connection))
      using(var reader=cmd.ExecuteReader())while(reader.Read()){
       string name=Convert.ToString(reader[0]);
       if(!string.IsNullOrWhiteSpace(name) && existing.Add(name))names.Add(name);
      }
     }
    }
   }
   names.Sort(StringComparer.CurrentCultureIgnoreCase);
   names.Insert(0,"Consumidor");
   return names;
  }
  void ChooseCustomerInWindow(){ChooseCustomerInWindow(false);}
  bool ChooseCustomerInWindow(bool fiadoRequired){
   try{
    var names=GetCustomerNames();
    if(fiadoRequired)names.RemoveAll(name=>
     string.Equals(name,"Consumidor",StringComparison.OrdinalIgnoreCase));
    using(var dialog=new StyledDialogForm{Text=fiadoRequired?"PDV | Fiado - Selecionar cliente":"PDV | Selecionar cliente",Width=535,Height=535,MinimumSize=new Size(430,380),StartPosition=FormStartPosition.CenterParent,BackColor=Color.FromArgb(229,242,255)}){
     var search=new TextBox{Dock=DockStyle.Top,Font=new Font("Segoe UI",12),Height=36};
     var hint=new Label{Text="Pesquisar cliente pelo nome:",Dock=DockStyle.Top,Height=30,Font=new Font("Segoe UI",10,FontStyle.Bold)};
     var list=new ListBox{Dock=DockStyle.Fill,Font=new Font("Segoe UI",12),IntegralHeight=false};
     var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=50,FlowDirection=FlowDirection.LeftToRight,Padding=new Padding(8,4,8,4)};
     var select=new Button{Text="Selecionar cliente",Width=160,Height=38,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
     var register=new Button{Text="Cadastrar novo",Width=145,Height=38,BackColor=Color.FromArgb(31,104,172),ForeColor=Color.White};
     var cancel=new Button{Text="Cancelar",Dock=DockStyle.Bottom,Height=37};
     Action fill=()=>{
      string filter=search.Text.Trim();
      list.BeginUpdate();
      try{
       list.Items.Clear();
       foreach(string name in names)
        if(filter.Length==0||name.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0)
         list.Items.Add(name);
      }finally{list.EndUpdate();}
      if(!fiadoRequired&&list.Items.Count>0)list.SelectedIndex=0;
     };
     search.TextChanged+=(sender,args)=>fill();
     select.Click+=(sender,args)=>{if(list.SelectedItem!=null){dialog.Tag=Convert.ToString(list.SelectedItem);dialog.DialogResult=DialogResult.OK;}};
     register.Click+=(sender,args)=>{if(QuickRegisterCustomer()){dialog.Tag=customer.Text;dialog.DialogResult=DialogResult.OK;}};
     list.DoubleClick+=(sender,args)=>{if(list.SelectedItem!=null){dialog.Tag=Convert.ToString(list.SelectedItem);dialog.DialogResult=DialogResult.OK;}};
     cancel.Click+=(sender,args)=>dialog.DialogResult=DialogResult.Cancel;
     actions.Controls.Add(select);actions.Controls.Add(register);
     // Layout em linhas fixas: nenhum Dock.Top/Bottom pode cobrir a lista.
     var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,
      Padding=new Padding(12,10,12,10),Margin=Padding.Empty};
     layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
     layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
     layout.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
     layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
     layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
     layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
     hint.Dock=DockStyle.Fill;search.Dock=DockStyle.Fill;
     list.Dock=DockStyle.Fill;list.Margin=new Padding(0,5,0,5);
     actions.Dock=DockStyle.Fill;actions.WrapContents=false;
     cancel.Dock=DockStyle.Fill;
     layout.Controls.Add(hint,0,0);
     layout.Controls.Add(search,0,1);
     layout.Controls.Add(list,0,2);
     layout.Controls.Add(actions,0,3);
     layout.Controls.Add(cancel,0,4);
     dialog.Controls.Add(layout);
     fill();
     if(dialog.ShowDialog(this)!=DialogResult.OK||!(dialog.Tag is string))return false;
     string selected=((string)dialog.Tag).Trim();
     if(fiadoRequired && (selected.Length<2||
      string.Equals(selected,"Consumidor",StringComparison.OrdinalIgnoreCase)||
      !CustomerRegistered(selected))){
      MessageBox.Show("Selecione ou cadastre um cliente identificado para o Fiado.","Cliente obrigatorio");
      return false;
     }
     customer.Text=selected;return true;
    }
   }catch(Exception ex){
    MessageBox.Show("Não foi possível listar os clientes: "+ex.Message,"Clientes",MessageBoxButtons.OK,MessageBoxIcon.Error);
    return false;
   }
  }
  bool CustomerRegistered(string name){
   if(string.IsNullOrWhiteSpace(name))return false;
   using(var connection=Open()){
    using(var check=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='customers'",connection)){
     if(Convert.ToInt32(check.ExecuteScalar())>0){
      using(var cmd=new SQLiteCommand("SELECT COUNT(*) FROM customers WHERE LOWER(TRIM(name))=LOWER(TRIM(@name))",connection)){
       cmd.Parameters.AddWithValue("@name",name);
       if(Convert.ToInt32(cmd.ExecuteScalar())>0)return true;
      }
     }
    }
    // Clientes históricos existentes no Fiado continuam válidos, sem cópias.
    using(var cmd=new SQLiteCommand("SELECT COUNT(*) FROM sales WHERE LOWER(TRIM(COALESCE(customer_name,'')))=LOWER(TRIM(@name))",connection)){
     cmd.Parameters.AddWithValue("@name",name);
     return Convert.ToInt32(cmd.ExecuteScalar())>0;
    }
   }
  }
  static string CustomerDigits(string input){
   return new string((input??"").Where(char.IsDigit).ToArray());
  }
  bool QuickRegisterCustomer(){
   string initial=customer.Text.Trim();
   if(string.Equals(initial,"Consumidor",StringComparison.OrdinalIgnoreCase))initial="";
   using(var form=new StyledDialogForm{Text="PDV | Cadastro rápido de cliente",Width=550,Height=335,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(229,242,255)}){
    var name=new TextBox{Left=165,Top=20,Width=335,Text=initial,MaxLength=180,Font=new Font("Segoe UI",11)};
    var phone=new TextBox{Left=165,Top=70,Width=335,MaxLength=40,Font=new Font("Segoe UI",11)};
    var doc=new TextBox{Left=165,Top=120,Width=335,MaxLength=20,Font=new Font("Segoe UI",11)};
    var hint=new Label{Left=20,Top=165,Width=480,Height=42,Text="CPF/CNPJ e telefone opcionais. Informe o nome correto para vincular a venda ao Fiado."};
    var save=new Button{Left=165,Top=220,Width=195,Height=38,Text="Salvar e selecionar",BackColor=Color.FromArgb(20,90,167),ForeColor=Color.White};
    var cancel=new Button{Left=380,Top=220,Width=120,Height=38,Text="Cancelar"};
    cancel.Click+=(s,e)=>form.Close();
    form.Controls.AddRange(new Control[]{new Label{Text="Nome / Razão social",Left=20,Top=24,Width=135},
     new Label{Text="Telefone",Left=20,Top=74,Width=135},
     new Label{Text="CPF ou CNPJ",Left=20,Top=124,Width=135},name,phone,doc,hint,save,cancel});
    save.Click+=(s,e)=>{
     string newName=name.Text.Trim(),document=CustomerDigits(doc.Text);
     if(newName.Length<2||string.Equals(newName,"Consumidor",StringComparison.OrdinalIgnoreCase)){
      MessageBox.Show("Informe o nome do cliente. Consumidor não pode ser utilizado no Fiado.");return;
     }
     if(document.Length>0&&document.Length!=11&&document.Length!=14){
      MessageBox.Show("CPF/CNPJ deve conter 11 ou 14 dígitos. Confira ou deixe em branco.");return;
     }
     try{
      using(var connection=Open()){
       // O registro é feito uma vez. Se o nome já existir, apenas selecionar.
       bool found=false;
       using(var check=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='customers'",connection))
        found=Convert.ToInt32(check.ExecuteScalar())>0;
       if(found){
        using(var cmd=new SQLiteCommand("SELECT COUNT(*) FROM customers WHERE LOWER(TRIM(name))=LOWER(TRIM(@name))",connection)){
         cmd.Parameters.AddWithValue("@name",newName);
         if(Convert.ToInt32(cmd.ExecuteScalar())>0){
          customer.Text=newName;form.DialogResult=DialogResult.OK;return;
         }
        }
       }
       string backup=db+".antes-cadastro-rapido-cliente-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
       using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
        copy.Open();connection.BackupDatabase(copy,"main","main",-1,null,0);
       }
       using(var tx=connection.BeginTransaction()){
        using(var schema=new SQLiteCommand("CREATE TABLE IF NOT EXISTS customers (id INTEGER PRIMARY KEY AUTOINCREMENT,name TEXT NOT NULL,phone TEXT,document TEXT)",connection,tx))schema.ExecuteNonQuery();
        var columns=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using(var cmd=new SQLiteCommand("PRAGMA table_info(customers)",connection,tx))
        using(var reader=cmd.ExecuteReader())while(reader.Read())columns.Add(Convert.ToString(reader["name"]));
        if(!columns.Contains("name")||!columns.Contains("id"))throw new Exception("Cadastro de clientes incompatível.");
        if(!columns.Contains("phone"))using(var cmd=new SQLiteCommand("ALTER TABLE customers ADD COLUMN phone TEXT",connection,tx))cmd.ExecuteNonQuery();
        if(!columns.Contains("document"))using(var cmd=new SQLiteCommand("ALTER TABLE customers ADD COLUMN document TEXT",connection,tx))cmd.ExecuteNonQuery();
        using(var check=new SQLiteCommand("SELECT COUNT(*) FROM customers WHERE LOWER(TRIM(name))=LOWER(TRIM(@name)) OR (@doc<>'' AND REPLACE(REPLACE(REPLACE(COALESCE(document,''),'.',''),'-',''),'/','')=@doc)",connection,tx)){
         check.Parameters.AddWithValue("@name",newName);check.Parameters.AddWithValue("@doc",document);
         if(Convert.ToInt32(check.ExecuteScalar())>0)throw new Exception("Cliente já cadastrado com este nome ou CPF/CNPJ. Escolha o cadastro existente.");
        }
        long id;
        using(var insert=new SQLiteCommand("INSERT INTO customers(name,phone,document) VALUES(@name,@phone,@doc)",connection,tx)){
         insert.Parameters.AddWithValue("@name",newName);
         insert.Parameters.AddWithValue("@phone",phone.Text.Trim());
         insert.Parameters.AddWithValue("@doc",document);
         if(insert.ExecuteNonQuery()!=1)throw new Exception("Cliente não cadastrado.");
        }
        using(var cmd=new SQLiteCommand("SELECT last_insert_rowid()",connection,tx))id=Convert.ToInt64(cmd.ExecuteScalar());
        using(var audit=new SQLiteCommand("CREATE TABLE IF NOT EXISTS customer_registration_audit(id INTEGER PRIMARY KEY AUTOINCREMENT,customer_id INTEGER,action TEXT NOT NULL,old_name TEXT,old_phone TEXT,old_document TEXT,new_name TEXT,new_phone TEXT,new_document TEXT,changed_at TEXT NOT NULL)",connection,tx))audit.ExecuteNonQuery();
        using(var audit=new SQLiteCommand("INSERT INTO customer_registration_audit(customer_id,action,old_name,old_phone,old_document,new_name,new_phone,new_document,changed_at) VALUES(@id,'CADASTRO_RAPIDO_PDV','','','',@name,@phone,@doc,datetime('now','localtime'))",connection,tx)){
         audit.Parameters.AddWithValue("@id",id);audit.Parameters.AddWithValue("@name",newName);
         audit.Parameters.AddWithValue("@phone",phone.Text.Trim());audit.Parameters.AddWithValue("@doc",document);
         audit.ExecuteNonQuery();
        }
        tx.Commit();
       }
      }
      customer.Text=newName;form.DialogResult=DialogResult.OK;
     }catch(Exception ex){MessageBox.Show("Cadastro não salvo: "+ex.Message,"Cadastro rápido",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    };
    bool ok=form.ShowDialog(this)==DialogResult.OK;
    if(ok){customer.Text=name.Text.Trim();}
    return ok;
   }
  }
  static string SearchFoldSql(string column){
   string expression="LOWER(COALESCE("+column+",''))";
   string accented="áàâãäéèêëíìîïóòôõöúùûüçÁÀÂÃÄÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇ";
   string plain="aaaaaeeeeiiiiooooouuuucaaaaaeeeeiiiiooooouuuuc";
   for(int i=0;i<accented.Length;i++)expression="REPLACE("+expression+",'"+accented[i]+"','"+plain[i]+"')";
   return expression;
  }
  static string SearchFold(string term){
   string normalized=(term??"").ToLowerInvariant().Normalize(NormalizationForm.FormD);
   var result=new StringBuilder();
   foreach(char c in normalized)if(CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)result.Append(c);
   return result.ToString().Normalize(NormalizationForm.FormC);
  }
  // Cadastro por peso tem prioridade; descrição antiga pode indicar venda a granel.
  // Embalagens com peso nominal continuam em unidades, salvo marca explícita.
  internal static bool IsWeightSale(string description,bool registered){
   if(registered)return true;
   string name=SearchFold(description).Trim();
   const string kg=@"(?:kg|quilos?|quilogramas?)";
   if(System.Text.RegularExpressions.Regex.IsMatch(name,@"(?:/|\bpor\s+|\ba cada\s+)\s*"+kg+@"\b|\ba granel\b|\bvendid[oa]\s+por\s+peso\b"))return true;
   if(System.Text.RegularExpressions.Regex.IsMatch(name,@"\b(?:pacote|pct|embalagem|bandeja|caixa|unidade|un|peca|fardo|lata|pote|saco|enlatad[oa]|empanad[oa]|hamburguer|nuggets|sanduiche|pizza)\b"))return false;
   if(System.Text.RegularExpressions.Regex.IsMatch(name,@"\d\s*"+kg+@"\b|\d\s*(?:g|gr|gramas?|ml|l|litros?)\b"))return false;
   if(System.Text.RegularExpressions.Regex.IsMatch(name,@"\b"+kg+@"\b"))return true;
   return System.Text.RegularExpressions.Regex.IsMatch(name,@"^(?:salsichas?|linguicas?|calabresas?|frango|coxa\s+de\s+frango|sobrecoxa\s+de\s+frango|peito\s+de\s+frango|file\s+de\s+frango|asa\s+de\s+frango|coxinha\s+da\s+asa)\b");
  }
  static string WeightExpression(SQLiteConnection connection){
   var columns=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   using(var q=new SQLiteCommand("PRAGMA table_info(products)",connection))
   using(var rd=q.ExecuteReader())while(rd.Read())columns.Add(Convert.ToString(rd["name"]));
   foreach(string field in new[]{"sold_by_weight","is_weighted","por_peso"})
    if(columns.Contains(field))return "COALESCE("+field+",0)";
   return "0";
  }
  void SelectDetectedUnit(bool byWeight){
   if(!manualEntry&&!manualUnitChoice)saleUnit.SelectedItem=byWeight?"KG":"UN";
  }
  void ResetEntryUnit(){
   manualUnitChoice=false;
   if(!manualEntry)saleUnit.SelectedItem="UN";
  }
  void PositionSuggestions(){
   if(code.Parent==null||IsDisposed||!IsHandleCreated)return;
   Point location=PointToClient(code.Parent.PointToScreen(new Point(code.Left,code.Bottom)));
   suggestions.Left=Math.Max(0,Math.Min(location.X,ClientSize.Width-suggestions.Width));
   suggestions.Top=Math.Max(0,location.Y+3);
   suggestions.BringToFront();
  }
  void FindSuggestions(){
   string term=code.Text.Trim();
   if(term.Length<(manualEntry?1:2)){suggestions.Visible=false;return;}
   try{
    suggestions.Items.Clear();suggestionCodes.Clear();
    string folded=SearchFold(term);
    var matches=new List<Tuple<string,string,decimal,decimal,int,bool,bool>>();
    using(var connection=Open())
    using(var cmd=new SQLiteCommand("SELECT barcode,internal_code,name,price,stock,"+WeightExpression(connection)+" AS pdv_weight FROM products",connection))
    using(var reader=cmd.ExecuteReader())while(reader.Read()){
     string name=Convert.ToString(reader["name"]);
     string barcode=Convert.ToString(reader["barcode"]);
     string internalCode=Convert.ToString(reader["internal_code"]);
     string key=!string.IsNullOrWhiteSpace(barcode)?barcode:internalCode;
     if(string.IsNullOrWhiteSpace(key))continue;
     string normalized=SearchFold(name);
     bool begins=normalized.StartsWith(folded,StringComparison.Ordinal);
     if(!begins&&!normalized.Contains(folded)&&!barcode.StartsWith(term,StringComparison.OrdinalIgnoreCase)&&!internalCode.StartsWith(term,StringComparison.OrdinalIgnoreCase))continue;
     bool exact=string.Equals(barcode,term,StringComparison.OrdinalIgnoreCase)||string.Equals(internalCode,term,StringComparison.OrdinalIgnoreCase)||normalized==folded;
     matches.Add(Tuple.Create(name,key,Dec(reader["price"]),Dec(reader["stock"]),begins?0:1,IsWeightSale(name,Dec(reader["pdv_weight"])!=0m),exact));
    }
    var exactMatches=matches.Where(x=>x.Item7).ToList();
    if(exactMatches.Count==1)SelectDetectedUnit(exactMatches[0].Item6);
    else if(matches.Count==1)SelectDetectedUnit(matches[0].Item6);
    foreach(var item in matches.OrderBy(x=>x.Item5).ThenBy(x=>x.Item1,StringComparer.CurrentCultureIgnoreCase).Take(30)){
     int index=suggestions.Items.Add(item.Item1+"  |  R$ "+item.Item3.ToString("N2")+(item.Item6?"/kg":" /un")+"  |  QTD "+item.Item4.ToString("N3")+"  |  "+item.Item2);
     suggestionCodes[index]=item.Item2;
    }
    suggestions.Visible=suggestions.Items.Count>0;
    if(suggestions.Visible){PositionSuggestions();suggestions.BringToFront();if(manualEntry&&suggestions.SelectedIndex<0)suggestions.SelectedIndex=0;}
   }catch(Exception ex){suggestions.Visible=false;if(manualEntry)statusLookupError(ex.Message);}
  }
  void statusLookupError(string detail){if(!IsDisposed)Text="Lançamento rápido | Erro na busca: "+detail;}
  void ChooseSuggestion(){
   string selected;
   if(!suggestionCodes.TryGetValue(suggestions.SelectedIndex,out selected))return;
   suppressLookup=true;lookupDelay.Stop();suggestions.Visible=false;code.Text=selected;suppressLookup=false;
   AddProduct(true);
  }
  // Conferência explícita do estoque real antes da venda. Não permite estoque negativo.
  bool AdjustEmptyStock(Item item,decimal previous,decimal required){
   using(var dlg=new StyledDialogForm{Text="PDV | Ajustar estoque para continuar a venda",Width=610,Height=345,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(229,242,255)}){
    var info=new Label{Left=15,Top=12,Width=565,Height=75,Font=new Font("Segoe UI",11,FontStyle.Bold),ForeColor=Color.FromArgb(18,65,143),
     Text=item.Name+"\nEstoque registrado: "+previous.ToString("N3")+"  |  Necessário para a venda: "+required.ToString("N3")};
    var quantity=new NumericUpDown{Left=220,Top=100,Width=225,DecimalPlaces=3,Minimum=0,Maximum=10000000,Value=Math.Min(10000000,Math.Max(0,required))};
    var reason=new TextBox{Left=220,Top=151,Width=340,MaxLength=250,Text="Correção de quantidade após conferência física"};
    var save=new Button{Left=220,Top=210,Width=210,Height=40,Text="Salvar quantidade real",BackColor=Color.FromArgb(25,96,174),ForeColor=Color.White};
    var cancel=new Button{Left=445,Top=210,Width=115,Height=40,Text="Cancelar"};
    cancel.Click+=(s,e)=>dlg.Close();
    dlg.Controls.AddRange(new Control[]{info,quantity,reason,save,cancel,
     new Label{Left=15,Top=103,AutoSize=true,Text="Quantidade REAL disponível:"},
     new Label{Left=15,Top=154,AutoSize=true,Text="Motivo da conferência:"}});
    save.Click+=(s,e)=>{
     if(quantity.Value<required){MessageBox.Show("A quantidade real deve cobrir o item e as unidades já colocadas no carrinho.");return;}
     if(string.IsNullOrWhiteSpace(reason.Text)){MessageBox.Show("Informe o motivo da conferência.");return;}
     if(MessageBox.Show("Confirmar que existem "+quantity.Value.ToString("N3")+" unidades de "+item.Name+" fisicamente no estabelecimento?\nEsta operação ajustará o estoque cadastrado e ficará na auditoria.","Conferir estoque real",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
     try{
      string backup;
      using(var connection=Open()){
       using(var check=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('runtime_operation_context','stock_audit_log')",connection))
        if(Convert.ToInt32(check.ExecuteScalar())!=2)throw new Exception("Banco sem proteção ou auditoria. Nenhuma quantidade alterada.");
       backup=db+".antes-conferencia-pdv-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
       using(var dest=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
        dest.Open();connection.BackupDatabase(dest,"main","main",-1,null,0);
       }
       using(var tx=connection.BeginTransaction()){
        decimal before;
        using(var q=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",connection,tx)){
         q.Parameters.AddWithValue("@id",item.Id);
         object value=q.ExecuteScalar();
         if(value==null||value==DBNull.Value)throw new Exception("Produto não encontrado.");
         before=Dec(value);
        }
        if(before!=previous)throw new Exception("O estoque foi alterado por outra operação. Pesquise o produto novamente.");
        int oldAuthorized;string oldOperation;
        using(var q=new SQLiteCommand("SELECT authorized,operation FROM runtime_operation_context WHERE id=1",connection,tx))
        using(var rd=q.ExecuteReader()){
         if(!rd.Read())throw new Exception("Proteção do banco indisponível.");
         oldAuthorized=Convert.ToInt32(rd["authorized"]);oldOperation=Convert.ToString(rd["operation"]);
        }
        using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=1,operation='AJUSTE_MANUAL_PDV_AUDITADO' WHERE id=1",connection,tx))
         if(q.ExecuteNonQuery()!=1)throw new Exception("Falha na autorização de ajuste.");
        using(var q=new SQLiteCommand("UPDATE products SET stock=@next WHERE id=@id",connection,tx)){
         q.Parameters.AddWithValue("@next",quantity.Value);q.Parameters.AddWithValue("@id",item.Id);
         if(q.ExecuteNonQuery()!=1)throw new Exception("Estoque alterado simultaneamente. Nada gravado.");
        }
        using(var q=new SQLiteCommand("INSERT INTO stock_audit_log(product_id,product_name,barcode,event_type,quantity_before,quantity_after,quantity_delta,reference_type,reason) VALUES(@id,@name,@barcode,'AJUSTE_MANUAL_PDV',@before,@after,@difference,'ESTOQUE',@reason)",connection,tx)){
         q.Parameters.AddWithValue("@id",item.Id);q.Parameters.AddWithValue("@name",item.Name);q.Parameters.AddWithValue("@barcode",item.Barcode);
         q.Parameters.AddWithValue("@before",before);q.Parameters.AddWithValue("@after",quantity.Value);q.Parameters.AddWithValue("@difference",quantity.Value-before);
         q.Parameters.AddWithValue("@reason",reason.Text.Trim());if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao auditar ajuste.");
        }
        using(var q=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=@auth,operation=@operation WHERE id=1",connection,tx)){
         q.Parameters.AddWithValue("@auth",oldAuthorized);q.Parameters.AddWithValue("@operation",oldOperation);
         if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao restaurar proteção.");
        }
        tx.Commit();
       }
      }
      dlg.DialogResult=DialogResult.OK;
      MessageBox.Show("Quantidade real conferida e registrada na auditoria. Backup criado: "+backup,"Estoque do PDV");
     }catch(Exception ex){MessageBox.Show("Estoque não alterado: "+ex.Message,"PDV",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    };
    return dlg.ShowDialog(this)==DialogResult.OK;
   }
  }
  // Ao escolher um produto da lista, informar a quantidade antes de inserir no carrinho.
  // Leitura direta por codigo de barras continua usando a quantidade do PDV, sem abrir popup.
  decimal? AskProductQuantity(Item product,decimal defaultQuantity){
   using(var dialog=new StyledDialogForm{Text="PDV | Quantidade do produto",Width=540,Height=290,MinimumSize=new Size(480,265),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.FromArgb(229,242,255),KeyPreview=true}){
    var name=new Label{Text=product.Name,Left=20,Top=19,Width=475,Height=54,Font=new Font("Segoe UI",12,FontStyle.Bold),ForeColor=Color.FromArgb(20,69,147)};
    bool byWeight=Convert.ToString(saleUnit.SelectedItem)=="KG";
    var caption=new Label{Text=byWeight?"Quantidade (kg):":"Quantidade (unidades):",Left=20,Top=92,Width=210,Height=28,Font=new Font("Segoe UI",10,FontStyle.Bold)};
    var amount=new NumericUpDown{Left=236,Top=86,Width=240,Height=37,DecimalPlaces=byWeight?3:0,Increment=byWeight?0.001m:1m,Minimum=byWeight?0.001m:1m,Maximum=999999m,Value=Math.Max(byWeight?0.001m:1m,Math.Min(999999m,byWeight?defaultQuantity:Math.Ceiling(defaultQuantity))),Font=new Font("Segoe UI",14,FontStyle.Bold)};
    var add=new Button{Text="Adicionar ao carrinho",Left=20,Top=159,Width=245,Height=44,DialogResult=DialogResult.OK,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
    var cancel=new Button{Text="Cancelar",Left=283,Top=159,Width=193,Height=44,DialogResult=DialogResult.Cancel};
    dialog.Controls.AddRange(new Control[]{name,caption,amount,add,cancel});
    dialog.AcceptButton=add;dialog.CancelButton=cancel;
    dialog.Shown+=(sender,args)=>{amount.Focus();amount.Select(0,amount.Text.Length);};
    return dialog.ShowDialog(this)==DialogResult.OK?(decimal?)amount.Value:null;
   }
  }
  // Uma lista completa, sem paginação nem janela adicional. Consultar não movimenta o banco.
  void ShowStockInPdv(){
   if(!manualEntry)return;
   lookupDelay.Stop();suggestions.Visible=false;stockViewOpen=true;
   grid.Visible=false;stockView.Visible=true;LoadStockInPdv();if(stockSearch!=null&&stockSearch.CanFocus)stockSearch.Focus();
  }
  void ShowSaleCart(){
   if(!manualEntry)return;
   stockViewOpen=false;stockView.Visible=false;grid.Visible=true;code.Focus();
  }
  long StockSelectionId(){
   if(stockView==null||stockView.IsDisposed||stockView.CurrentRow==null||!stockView.Columns.Contains("ID"))return 0L;
   var cell=stockView.CurrentRow.Cells["ID"];
   if(cell==null)return 0L;
   var value=cell.Value;
   return value==null||value==DBNull.Value?0L:Convert.ToInt64(value);
  }
  void LoadStockInPdv(){
   if(!manualEntry||!stockViewOpen)return;
   try{
    long beforeSelection=0;
    try{beforeSelection=StockSelectionId();}catch(NullReferenceException){beforeSelection=0;}
    var table=new DataTable();
    table.Columns.Add("ID",typeof(long));table.Columns.Add("Código");
    table.Columns.Add("Código de barras");table.Columns.Add("Descrição");
    table.Columns.Add("Em estoque",typeof(decimal));table.Columns.Add("Preço",typeof(decimal));
    table.Columns.Add("Custo",typeof(decimal));table.Columns.Add("Qtd. lançada",typeof(decimal));
    string term=stockSearch.Text.Trim();
    using(var cn=Open())
    using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,stock,price,cost FROM products WHERE (@term='' OR name LIKE @search OR barcode LIKE @search OR internal_code LIKE @search) ORDER BY name COLLATE NOCASE,id",cn)){
     cmd.Parameters.AddWithValue("@term",term);
     cmd.Parameters.AddWithValue("@search","%"+term+"%");
     using(var rd=cmd.ExecuteReader())while(rd.Read()){
      long id=Convert.ToInt64(rd["id"]);
      table.Rows.Add(id,Convert.ToString(rd["internal_code"]),Convert.ToString(rd["barcode"]),
       Convert.ToString(rd["name"]),Dec(rd["stock"]),Dec(rd["price"]),Dec(rd["cost"]),
       cart.Where(x=>x.Id==id).Sum(x=>x.Qty));
     }
    }
    stockView.DataSource=table;
    if(stockView==null||stockView.IsDisposed)return;
    if(stockView.Columns.Contains("ID"))stockView.Columns["ID"].Visible=false;
    if(stockView.Columns.Contains("Descrição"))stockView.Columns["Descrição"].MinimumWidth=295;
    foreach(string column in new[]{"Em estoque","Preço","Custo","Qtd. lançada"})
     if(stockView.Columns.Contains(column))
      stockView.Columns[column].DefaultCellStyle.Format=(column=="Em estoque"||column=="Qtd. lançada")?"N3":"N2";
    stockHint.Text=table.Rows.Count+" produtos | Selecione e clique em Editar Qtd. / Preço (ou dê duplo clique)";
    if(beforeSelection>0){
     foreach(DataGridViewRow row in stockView.Rows)if(!row.IsNewRow && row.Cells["ID"]!=null && row.Cells["ID"].Value!=null && row.Cells["ID"].Value!=DBNull.Value && Convert.ToInt64(row.Cells["ID"].Value)==beforeSelection){
      stockView.CurrentCell=row.Cells["Descrição"];break;
     }
    }
   }catch(Exception ex){
    stockHint.Text="Erro ao carregar";
    MessageBox.Show("Erro ao listar produtos no PDV: "+ex.Message,"Lançamento rápido",MessageBoxButtons.OK,MessageBoxIcon.Error);
   }
  }
  // Inclui ou altera somente o produto escolhido. Nenhuma venda é gravada ao listar o catálogo.
  void EditSelectedStockInPdv(){
   if(!manualEntry||!stockViewOpen)return;
   long id=StockSelectionId();
   if(id<=0){MessageBox.Show("Selecione um produto no estoque.");return;}
   try{
    Item selected=null;decimal available=0;
    using(var cn=Open())
    using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,stock,price,cost FROM products WHERE id=@id",cn)){
     cmd.Parameters.AddWithValue("@id",id);
     using(var rd=cmd.ExecuteReader())if(rd.Read()){
      selected=new Item{Id=id,Barcode=Convert.ToString(rd["barcode"]),InternalCode=Convert.ToString(rd["internal_code"]),
       Name=Convert.ToString(rd["name"]),Price=Dec(rd["price"]),Cost=Dec(rd["cost"])};
      available=Dec(rd["stock"]);
     }
    }
    if(selected==null){MessageBox.Show("Produto não encontrado.");return;}
    string unit=Convert.ToString(saleUnit.SelectedItem)=="KG"?"KG":"UN";
    Item existing=cart.FirstOrDefault(x=>x.Id==id&&x.Unit==unit);
    using(var dialog=new StyledDialogForm{Text="Lançamento rápido | Quantidade e preço",
     Width=510,Height=300,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
     MaximizeBox=false,MinimizeBox=false,BackColor=Color.White}){
     var name=new Label{Text=selected.Name,Left=16,Top=16,Width=465,Height=45,Font=new Font("Segoe UI",11,FontStyle.Bold)};
     var quantity=new NumericUpDown{Left=175,Top=75,Width=200,Minimum=unit=="KG"?0.001m:1m,
      Maximum=999999,DecimalPlaces=unit=="KG"?3:0,Increment=unit=="KG"?0.001m:1m,Value=existing==null?1m:existing.Qty};
     var price=new NumericUpDown{Left=175,Top=118,Width=200,Minimum=0,Maximum=99999999,
      DecimalPlaces=2,Value=existing==null?selected.Price:existing.Price};
     var preview=new Label{Left=17,Top=166,Width=460,Height=28,Font=new Font("Segoe UI",11,FontStyle.Bold),
      ForeColor=Color.FromArgb(22,75,160)};
     Action refresh=()=>preview.Text="Subtotal: R$ "+Math.Round(quantity.Value*price.Value,2).ToString("N2");
     quantity.ValueChanged+=(s,e)=>refresh();price.ValueChanged+=(s,e)=>refresh();refresh();
     var ok=new Button{Text=existing==null?"INCLUIR NA VENDA":"SALVAR ALTERAÇÕES",Left=175,Top=209,Width=200,Height=36,
      BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
     var cancel=new Button{Text="Cancelar",Left=385,Top=209,Width=100,Height=36};
     ok.Click+=(s,e)=>{if(price.Value<=0){MessageBox.Show("Preço deve ser maior que zero.");return;}dialog.DialogResult=DialogResult.OK;};
     cancel.Click+=(s,e)=>dialog.DialogResult=DialogResult.Cancel;
     dialog.Controls.AddRange(new Control[]{name,
      new Label{Text="Quantidade da venda:",Left=16,Top=80,Width=155},
      new Label{Text="Preço desta venda:",Left=16,Top=123,Width=155},
      quantity,price,preview,ok,cancel});
     dialog.AcceptButton=ok;dialog.CancelButton=cancel;
     if(dialog.ShowDialog(this)!=DialogResult.OK)return;
     decimal required=quantity.Value+cart.Where(x=>x.Id==id&&!object.ReferenceEquals(x,existing)).Sum(x=>x.Qty);
     if(available<required){
      if(!AdjustEmptyStock(selected,available,required))return;
      using(var cn=Open())
      using(var cmd=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",cn)){
       cmd.Parameters.AddWithValue("@id",id);available=Dec(cmd.ExecuteScalar());
      }
      if(available<required){MessageBox.Show("Estoque insuficiente. Item não incluído.");return;}
     }
     if(existing==null){selected.Qty=quantity.Value;selected.Price=price.Value;selected.Unit=unit;cart.Add(selected);}
     else{existing.Qty=quantity.Value;existing.Price=price.Value;}
     Render();LoadStockInPdv();stockView.Focus();
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível editar o item: "+ex.Message,"Lançamento rápido",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  // Abrir o mesmo cadastro de produtos do Armazem, com estoque inteiro e edicao auditada.
  // Nao recria cadastros nem altera historico de vendas anotadas.
  void OpenFullInventoryForManualSales(){
   if(!manualEntry)return;
   try{
    lookupDelay.Stop();suggestions.Visible=false;
    long selectedStockProductId=0;
    using(var products=new ProdutosForm(db,true)){
     if(products.ShowDialog(this)==DialogResult.OK)
      selectedStockProductId=products.SelectedQuickSaleProductId;
    }
    // Atualizar apenas os dados dos itens ja presentes no carrinho ainda nao finalizado.
    // Os itens e quantidades permanecem; alteracoes feitas no cadastro refletem no lancamento.
    int changed=0;
    using(var conn=Open()){
     foreach(var item in cart){
      using(var cmd=new SQLiteCommand("SELECT name,barcode,internal_code,price,cost FROM products WHERE id=@id",conn)){
       cmd.Parameters.AddWithValue("@id",item.Id);
       using(var rd=cmd.ExecuteReader()){
        if(!rd.Read())continue;
        string name=Convert.ToString(rd["name"]),barcode=Convert.ToString(rd["barcode"]),internalCode=Convert.ToString(rd["internal_code"]);
        decimal price=Dec(rd["price"]),cost=Dec(rd["cost"]);
        if(item.Name!=name||item.Barcode!=barcode||item.InternalCode!=internalCode||item.Price!=price||item.Cost!=cost){
         item.Name=name;item.Barcode=barcode;item.InternalCode=internalCode;item.Price=price;item.Cost=cost;changed++;
        }
       }
      }
     }
    }
    Render();
    if(changed>0)MessageBox.Show(changed+" item(ns) do carrinho foram atualizados com nome, custo e preco cadastrados. Confira os totais antes de finalizar.","Lançamento rápido",MessageBoxButtons.OK,MessageBoxIcon.Information);
    if(selectedStockProductId>0)AddQuickInventoryProduct(selectedStockProductId);
    code.Focus();
   }catch(Exception ex){MessageBox.Show("Nao foi possivel abrir ou atualizar o estoque: "+ex.Message,"Lançamento rápido",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  // Usa o ID exato selecionado no Estoque Completo; assim o produto vira item
  // da venda anotada, passando pelas mesmas validacoes de quantidade e estoque do PDV.
  void AddQuickInventoryProduct(long productId){
   if(!manualEntry||productId<=0)return;
   try{
    Item selected=null;decimal available=0m;
    using(var cn=Open())
    using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,price,cost,stock FROM products WHERE id=@id",cn)){
     cmd.Parameters.AddWithValue("@id",productId);
     using(var rd=cmd.ExecuteReader()){
      if(rd.Read()){
       selected=new Item{Id=Convert.ToInt64(rd["id"]),Barcode=Convert.ToString(rd["barcode"]),InternalCode=Convert.ToString(rd["internal_code"]),Name=Convert.ToString(rd["name"]),Price=Dec(rd["price"]),Cost=Dec(rd["cost"])};
       available=Dec(rd["stock"]);
      }
     }
    }
    if(selected==null){MessageBox.Show("Produto nao encontrado no estoque. Consulte o cadastro.");return;}
    decimal? entered=AskProductQuantity(selected,qty.Value);
    if(!entered.HasValue)return;
    decimal quantity=entered.Value;
    string unit=Convert.ToString(saleUnit.SelectedItem)=="KG"?"KG":"UN";
    decimal required=quantity+cart.Where(x=>x.Id==selected.Id).Sum(x=>x.Qty);
    if(available<required){
     if(!AdjustEmptyStock(selected,available,required))return;
     using(var cn=Open())
     using(var cmd=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",cn)){
      cmd.Parameters.AddWithValue("@id",selected.Id);
      available=Dec(cmd.ExecuteScalar());
     }
     if(available<required){MessageBox.Show("Estoque insuficiente para a quantidade informada.");return;}
    }
    var existing=cart.FirstOrDefault(x=>x.Id==selected.Id&&x.Unit==unit);
    if(existing!=null)existing.Qty+=quantity;
    else{selected.Qty=quantity;selected.Unit=unit;cart.Add(selected);}
    qty.Value=1;Render();
    MessageBox.Show(selected.Name+" adicionado a venda anotada. Para alterar a quantidade ou o preco apenas desta venda, use Editar Qtd./Preco.","Lancamento rapido",MessageBoxButtons.OK,MessageBoxIcon.Information);
   }catch(Exception ex){MessageBox.Show("Nao foi possivel adicionar o produto: "+ex.Message,"Lancamento rapido",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }

  // Importacao assistida: uma venda por vez, sem gravacao automatica.
  // CSV UTF-8: venda;produto;quantidade;pagamento (data e hora opcionais).
  sealed class NotebookLine {public string Sale,Product,Payment,Date;public decimal Quantity;}
  static string[] SplitNotebookCsv(string line,char separator){
   var fields=new List<string>();var value=new StringBuilder();bool quoted=false;
   for(int i=0;i<line.Length;i++){
    char ch=line[i];
    if(ch=='"'){if(quoted&&i+1<line.Length&&line[i+1]=='"'){value.Append('"');i++;}else quoted=!quoted;}
    else if(ch==separator&&!quoted){fields.Add(value.ToString().Trim());value.Length=0;}
    else value.Append(ch);
   }
   if(quoted)throw new FormatException("Aspas nao fechadas no CSV.");
   fields.Add(value.ToString().Trim());return fields.ToArray();
  }
  static string NotebookField(string[] cells,Dictionary<string,int> columns,params string[] keys){
   foreach(string key in keys){int index;if(columns.TryGetValue(key,out index)&&index<cells.Length)return cells[index].Trim();}
   return "";
  }
  Item ResolveNotebookProduct(SQLiteConnection cn,string requested,decimal quantity){
   var options=new List<Item>();
   using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,price,cost FROM products ORDER BY name,id",cn))
   using(var rd=cmd.ExecuteReader())while(rd.Read())options.Add(new Item{
    Id=Convert.ToInt64(rd["id"]),Barcode=Convert.ToString(rd["barcode"]),
    InternalCode=Convert.ToString(rd["internal_code"]),Name=Convert.ToString(rd["name"]),
    Price=Dec(rd["price"]),Cost=Dec(rd["cost"]),Qty=quantity});
   using(var dialog=new StyledDialogForm{Text="Conferir produto do caderno",Width=720,Height=510,
    MinimumSize=new Size(530,390),StartPosition=FormStartPosition.CenterParent}){
    var title=new Label{Text="Produto anotado: "+requested+"\nEscolha o produto correto do cadastro:",Dock=DockStyle.Top,Height=64,Font=new Font("Segoe UI",10,FontStyle.Bold)};
    var search=new TextBox{Dock=DockStyle.Top,Text=requested,Font=new Font("Segoe UI",11)};
    var list=new ListBox{Dock=DockStyle.Fill,Font=new Font("Segoe UI",10),IntegralHeight=false};
    var panel=new Panel{Dock=DockStyle.Bottom,Height=54};
    var ok=new Button{Text="Usar produto selecionado",Width=220,Height=38,Left=10,Top=7};
    var cancel=new Button{Text="Cancelar importacao",Width=160,Height=38,Left=245,Top=7,DialogResult=DialogResult.Cancel};
    panel.Controls.Add(ok);panel.Controls.Add(cancel);
    var visible=new List<Item>();
    Action refresh=()=>{
     visible.Clear();list.Items.Clear();
     string term=SearchFold(search.Text).Trim();
     var words=term.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
     foreach(var product in options){
      string name=SearchFold(product.Name);
      if(words.Length>0&&!words.All(w=>name.Contains(w))&&
       !name.Contains(term)&&product.Barcode!=search.Text.Trim()&&product.InternalCode!=search.Text.Trim())continue;
      visible.Add(product);
      list.Items.Add(product.Name+" | "+product.Barcode+" | R$ "+product.Price.ToString("N2"));
     }
    };
    search.TextChanged+=(sender,args)=>refresh();
    ok.Click+=(sender,args)=>{if(list.SelectedIndex<0){MessageBox.Show("Selecione um produto.");return;}dialog.DialogResult=DialogResult.OK;};
    list.DoubleClick+=(sender,args)=>{if(list.SelectedIndex>=0)dialog.DialogResult=DialogResult.OK;};
    dialog.Controls.Add(list);dialog.Controls.Add(panel);dialog.Controls.Add(search);dialog.Controls.Add(title);
    dialog.AcceptButton=ok;dialog.CancelButton=cancel;refresh();
    if(dialog.ShowDialog(this)!=DialogResult.OK||list.SelectedIndex<0)throw new Exception("Selecao de produto cancelada. Nenhum item foi carregado.");
    return visible[list.SelectedIndex];
   }
  }
  void ImportNotebookSales(){
   if(cart.Count>0){MessageBox.Show("O carrinho atual esta em uso. Limpe-o antes de importar, sem perder os dados.");return;}
   using(var picker=new OpenFileDialog{Title="Importar vendas anotadas diretamente no historico",Filter="CSV (*.csv)|*.csv"}){
    if(picker.ShowDialog(this)!=DialogResult.OK)return;
    try{
     var lines=File.ReadAllLines(picker.FileName,Encoding.UTF8);
     if(lines.Length<2)throw new Exception("Arquivo vazio.");
     char separator=lines[0].Count(x=>x==';')>=lines[0].Count(x=>x==',')?';':',';
     var headers=SplitNotebookCsv(lines[0].TrimStart('\uFEFF'),separator);
     var columns=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
     for(int i=0;i<headers.Length;i++)columns[SearchFold(headers[i]).Replace(" ","").Replace("_","")]=i;
     if(!columns.ContainsKey("venda")&&!columns.ContainsKey("numerovenda"))throw new Exception("Coluna Venda ausente.");
     var entries=new List<NotebookLine>();
     for(int i=1;i<lines.Length;i++){
      if(string.IsNullOrWhiteSpace(lines[i]))continue;
      var cells=SplitNotebookCsv(lines[i],separator);
      string qty=NotebookField(cells,columns,"quantidade","qtd");decimal quantity;
      if(!decimal.TryParse(qty,NumberStyles.Number,CultureInfo.GetCultureInfo("pt-BR"),out quantity)||quantity<=0)
       throw new Exception("Quantidade invalida na linha "+(i+1));
      entries.Add(new NotebookLine{Sale=NotebookField(cells,columns,"venda","numerovenda"),
       Product=NotebookField(cells,columns,"produto","descricao"),Quantity=quantity,
       Payment=NotebookField(cells,columns,"pagamento","formapagamento"),
       Date=NotebookField(cells,columns,"data","datavenda")});
     }
     var groups=entries.GroupBy(x=>x.Sale).ToList();
     if(groups.Count==0)throw new Exception("Nao ha vendas no arquivo.");
     DateTime saleDay=new DateTime(2026,10,27);
     using(var form=new StyledDialogForm{Text="Importar vendas diretamente",Width=620,Height=280,StartPosition=FormStartPosition.CenterParent}){
      var label=new Label{Dock=DockStyle.Top,Height=65,Text=groups.Count+" vendas / "+entries.Count+" itens. Importacao direta no historico, sem finalizar no PDV.\\nInforme a data das vendas e o cliente da venda fiada, se houver."};
      var date=new DateTimePicker{Dock=DockStyle.Top,Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy",Value=saleDay};
      var customer=new TextBox{Dock=DockStyle.Top,Text="",Font=new Font("Segoe UI",11)};
      var customerLabel=new Label{Dock=DockStyle.Top,Height=25,Text="Cliente do Fiado (opcional; pode editar depois em Vendas):"};
      var ok=new Button{Dock=DockStyle.Bottom,Height=44,Text="IMPORTAR TODAS AS VENDAS NO HISTORICO",DialogResult=DialogResult.OK};
      form.Controls.Add(customer);form.Controls.Add(customerLabel);form.Controls.Add(date);form.Controls.Add(label);form.Controls.Add(ok);
      if(form.ShowDialog(this)!=DialogResult.OK)return;
      saleDay=date.Value.Date;
      string fiadoCustomer=customer.Text.Trim();
      // Cliente ausente no caderno nao impede importacao historica.
      // O nome podera ser corrigido depois no modulo Vendas.
      if(fiadoCustomer.Length==0)fiadoCustomer="Consumidor";
      var resolved=new List<Tuple<string,List<Item>,string,DateTime,string>>();
      using(var cn=Open()){
       foreach(var group in groups){
        if(group.Any(x=>x.Payment!=group.First().Payment))throw new Exception("Pagamento diferente na venda "+group.Key);
        string method=SearchFold(group.First().Payment).ToUpperInvariant().Replace(" ","_");
        if(!new[]{"DINHEIRO","PIX","DEBITO","CREDITO","FIADO","ALIMENTACAO"}.Contains(method))
         throw new Exception("Pagamento nao reconhecido: "+group.First().Payment);
        DateTime when=saleDay.AddHours(12).AddSeconds(resolved.Count);
        if(!string.IsNullOrWhiteSpace(group.First().Date)){
         DateTime parsed;
         if(!DateTime.TryParse(group.First().Date,CultureInfo.GetCultureInfo("pt-BR"),DateTimeStyles.None,out parsed))
          throw new Exception("Data invalida na venda "+group.Key);
         when=parsed;
        }
        var items=new List<Item>();
        foreach(var entry in group){
         var matches=new List<Item>();
         using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,price,cost FROM products WHERE lower(name)=lower(@name) OR barcode=@name OR internal_code=@name",cn)){
          cmd.Parameters.AddWithValue("@name",entry.Product);
          using(var rd=cmd.ExecuteReader())while(rd.Read())matches.Add(new Item{Id=Convert.ToInt64(rd["id"]),
           Barcode=Convert.ToString(rd["barcode"]),InternalCode=Convert.ToString(rd["internal_code"]),
           Name=Convert.ToString(rd["name"]),Price=Dec(rd["price"]),Cost=Dec(rd["cost"]),Qty=entry.Quantity});
         }
         if(matches.Count!=1)matches=new List<Item>{ResolveNotebookProduct(cn,entry.Product,entry.Quantity)};
         if(matches[0].Price<=0)throw new Exception("Preco nao cadastrado: "+entry.Product);
         items.Add(matches[0]);
        }
        resolved.Add(Tuple.Create(group.Key,items,method,when,method=="FIADO"?fiadoCustomer:"Consumidor"));
       }
      }
      if(MessageBox.Show("Gravar "+resolved.Count+" vendas diretamente no historico?\\nNao sera necessario finalizar nenhuma venda.\\nO estoque atual NAO sera baixado novamente.","Confirmar importacao",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
      using(var cn=Open()){
       string backup=db+".antes-importar-caderno-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
       using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
        copy.Open();cn.BackupDatabase(copy,"main","main",-1,null,0);
       }
       using(var tx=cn.BeginTransaction()){
        using(var setup=new SQLiteCommand("CREATE TABLE IF NOT EXISTS notebook_imports (id INTEGER PRIMARY KEY AUTOINCREMENT,source_file TEXT NOT NULL,sale_number TEXT NOT NULL,sale_id INTEGER NOT NULL,UNIQUE(source_file,sale_number))",cn,tx))setup.ExecuteNonQuery();
        string source=Path.GetFileName(picker.FileName);
        foreach(var sale in resolved){
         using(var check=new SQLiteCommand("SELECT COUNT(*) FROM notebook_imports WHERE source_file=@source AND sale_number=@number",cn,tx)){
          check.Parameters.AddWithValue("@source",source);check.Parameters.AddWithValue("@number",sale.Item1);
          if(Convert.ToInt64(check.ExecuteScalar())>0)throw new Exception("Venda "+sale.Item1+" ja importada deste arquivo. Nenhuma venda duplicada foi gravada.");
         }
         decimal total=sale.Item2.Sum(x=>x.Price*x.Qty),cost=sale.Item2.Sum(x=>x.Cost*x.Qty),profit=total-cost;
         long id;
         using(var insert=new SQLiteCommand("INSERT INTO sales(customer_name,payment_method,gross_total,total_cost,net_profit,profit_reserve_10,created_at) VALUES(@customer,@method,@total,@cost,@profit,@reserve,@date); SELECT last_insert_rowid()",cn,tx)){
          insert.Parameters.AddWithValue("@customer",sale.Item5);insert.Parameters.AddWithValue("@method",sale.Item3);
          insert.Parameters.AddWithValue("@total",total);insert.Parameters.AddWithValue("@cost",cost);
          insert.Parameters.AddWithValue("@profit",profit);insert.Parameters.AddWithValue("@reserve",Math.Round(profit*.10M,2));
          insert.Parameters.AddWithValue("@date",sale.Item4.ToString("yyyy-MM-dd HH:mm:ss"));
          id=Convert.ToInt64(insert.ExecuteScalar());
         }
         foreach(var item in sale.Item2)using(var insert=new SQLiteCommand("INSERT INTO sale_items(sale_id,product_id,barcode,name,quantity,unit_price,unit_cost,total) VALUES(@sale,@product,@barcode,@name,@qty,@price,@cost,@total)",cn,tx)){
          insert.Parameters.AddWithValue("@sale",id);insert.Parameters.AddWithValue("@product",item.Id);
          insert.Parameters.AddWithValue("@barcode",item.Barcode);insert.Parameters.AddWithValue("@name",item.Name);
          insert.Parameters.AddWithValue("@qty",item.Qty);insert.Parameters.AddWithValue("@price",item.Price);
          insert.Parameters.AddWithValue("@cost",item.Cost);insert.Parameters.AddWithValue("@total",item.Price*item.Qty);
          insert.ExecuteNonQuery();
         }
         using(var payment=new SQLiteCommand("INSERT INTO sale_payments(sale_id,payment_method,amount) VALUES(@sale,@method,@amount)",cn,tx)){
          payment.Parameters.AddWithValue("@sale",id);payment.Parameters.AddWithValue("@method",sale.Item3);
          payment.Parameters.AddWithValue("@amount",total);payment.ExecuteNonQuery();
         }
         // Credito antecipado e aplicado somente pelo botao manual no Fiado.
         using(var mark=new SQLiteCommand("INSERT INTO notebook_imports(source_file,sale_number,sale_id) VALUES(@source,@number,@id)",cn,tx)){
          mark.Parameters.AddWithValue("@source",source);mark.Parameters.AddWithValue("@number",sale.Item1);mark.Parameters.AddWithValue("@id",id);mark.ExecuteNonQuery();
         }
        }
        tx.Commit();
       }
      }
      MessageBox.Show(resolved.Count+" vendas importadas diretamente no historico. Nenhuma finalizacao manual necessaria.");
     }
    }catch(Exception ex){MessageBox.Show("Importacao nao concluida: "+ex.Message,"Importar vendas",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   }
  }

  void AddProduct(bool askQuantity=false) {
   string search=code.Text.Trim();if(search.Length==0)return;
   try {
    var matches=new List<Item>();
    var stocks=new Dictionary<long,decimal>();
    using(var connection=Open()){
     string weightSql=WeightExpression(connection);
     // Priorizar a busca exata por código; pesquisar descrição apenas se não houver código correspondente.
     using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,price,cost,stock,"+weightSql+" AS pdv_weight FROM products WHERE barcode=@code OR internal_code=@code ORDER BY name,id LIMIT 101",connection)){
      cmd.Parameters.AddWithValue("@code",search);
      using(var reader=cmd.ExecuteReader())while(reader.Read()){
       var item=new Item {Id=Convert.ToInt64(reader["id"]),Barcode=Convert.ToString(reader["barcode"]),InternalCode=Convert.ToString(reader["internal_code"]),Name=Convert.ToString(reader["name"]),Price=Dec(reader["price"]),Cost=Dec(reader["cost"]),SoldByWeight=IsWeightSale(Convert.ToString(reader["name"]),Dec(reader["pdv_weight"])!=0m)};
       matches.Add(item);stocks[item.Id]=Dec(reader["stock"]);
      }
     }
     if(matches.Count==0){
      using(var cmd=new SQLiteCommand("SELECT id,barcode,internal_code,name,price,cost,stock,"+weightSql+" AS pdv_weight FROM products ORDER BY name,id",connection)){
       using(var reader=cmd.ExecuteReader())while(reader.Read()){
        if(!SearchFold(Convert.ToString(reader["name"])).Contains(SearchFold(search)))continue;
        if(matches.Count>=101)break;
        var item=new Item {Id=Convert.ToInt64(reader["id"]),Barcode=Convert.ToString(reader["barcode"]),InternalCode=Convert.ToString(reader["internal_code"]),Name=Convert.ToString(reader["name"]),Price=Dec(reader["price"]),Cost=Dec(reader["cost"]),SoldByWeight=IsWeightSale(Convert.ToString(reader["name"]),Dec(reader["pdv_weight"])!=0m)};
        matches.Add(item);stocks[item.Id]=Dec(reader["stock"]);
       }
      }
     }
    }
    if(matches.Count==0){
     if(MessageBox.Show("Produto não cadastrado: "+search+"\\n\\nAbrir o cadastro de produto agora?","Produto não encontrado",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){
      using(var products=new ProdutosForm(db))products.OpenNewProduct(search);
      // Após o cadastro, mantenha a pesquisa e tente localizar o novo produto novamente.
      code.Text=search;code.Focus();code.SelectAll();
      MessageBox.Show("Se o produto foi salvo, pressione Enter para incluí-lo na venda.","Voltar ao PDV");
     }
     return;
    }
    if(matches.Count>1 && matches.Count(x=>string.Equals((x.Barcode??"").Trim(),search,StringComparison.OrdinalIgnoreCase))>1){MessageBox.Show("Atenção: existem produtos diferentes cadastrados com o mesmo código de barras. Confira a descrição e o preço antes de selecionar.","Código de barras duplicado",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    if(matches.Count>1 && matches.Count(x=>string.Equals((x.InternalCode??"").Trim(),search,StringComparison.OrdinalIgnoreCase))>1){MessageBox.Show("Atenção: existem produtos diferentes cadastrados com o mesmo código interno. Confira a descrição e o preço antes de selecionar.","Código interno duplicado",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    if(matches.Count>100){matches.RemoveAt(100);MessageBox.Show("A pesquisa encontrou mais de 100 produtos. Exibindo os primeiros 100; refine a descrição ou informe o código para localizar o produto desejado.","Muitos resultados");}
    Item selected=matches[0];
    if(matches.Count>1){
     using(var dialog=new StyledDialogForm {Text="Selecione o produto",Width=780,Height=500,StartPosition=FormStartPosition.CenterParent,MinimumSize=new Size(580,350)}){
      var list=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
      var dt=new DataTable();dt.Columns.Add("Código de barras");dt.Columns.Add("Código interno");dt.Columns.Add("Descrição");dt.Columns.Add("Preço");dt.Columns.Add("Estoque");
      foreach(var item in matches)dt.Rows.Add(item.Barcode,item.InternalCode,item.Name,item.Price.ToString("N2"),stocks[item.Id].ToString("N3"));
      list.DataSource=dt;
      list.Columns[2].FillWeight=260;
      var choose=new Button {Text="Adicionar selecionado",Dock=DockStyle.Bottom,Height=45,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
      choose.Click+=(s,e)=>{if(list.CurrentRow!=null){dialog.Tag=list.CurrentRow.Index;dialog.DialogResult=DialogResult.OK;}};
      list.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0){dialog.Tag=e.RowIndex;dialog.DialogResult=DialogResult.OK;}};
      dialog.KeyPreview=true;
      dialog.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){dialog.DialogResult=DialogResult.Cancel;e.Handled=true;}else if(e.KeyCode==Keys.Enter && list.CurrentRow!=null){dialog.Tag=list.CurrentRow.Index;dialog.DialogResult=DialogResult.OK;e.Handled=true;e.SuppressKeyPress=true;}};
      var cancel=new Button {Text="Cancelar seleção",Dock=DockStyle.Bottom,Height=38};
      cancel.Click+=(s,e)=>{dialog.DialogResult=DialogResult.Cancel;};
      dialog.Controls.Add(list);dialog.Controls.Add(cancel);dialog.Controls.Add(choose);
      if(dialog.ShowDialog(this)!=DialogResult.OK||!(dialog.Tag is int))return;
      int selectedIndex=(int)dialog.Tag;
      if(selectedIndex<0||selectedIndex>=matches.Count)return;
      selected=matches[selectedIndex];
     }
    }
    SelectDetectedUnit(selected.SoldByWeight);
    bool byWeight=Convert.ToString(saleUnit.SelectedItem)=="KG";
    decimal quantity=qty.Value;
    // Não lançar 1 kg automaticamente quando a balança ainda não foi informada.
    if(askQuantity||(!manualEntry&&byWeight&&quantity==1m)){
     decimal? entered=AskProductQuantity(selected,quantity);
     if(!entered.HasValue)return;
     quantity=entered.Value;
    }
    string unit=Convert.ToString(saleUnit.SelectedItem)=="KG"?"KG":"UN";
    var existing=cart.FirstOrDefault(x=>x.Id==selected.Id&&x.Unit==unit);
    decimal required=quantity+cart.Where(x=>x.Id==selected.Id).Sum(x=>x.Qty);
    if(stocks[selected.Id]<required){
     // Para estoque zerado ou insuficiente, permitir conferência física autorizada.
     if(!AdjustEmptyStock(selected,stocks[selected.Id],required))return;
     using(var refreshed=Open())
     using(var check=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",refreshed)){
      check.Parameters.AddWithValue("@id",selected.Id);
      stocks[selected.Id]=Dec(check.ExecuteScalar());
     }
     if(stocks[selected.Id]<required){MessageBox.Show("Quantidade ainda insuficiente para a venda.");return;}
    }
    if(existing!=null)existing.Qty+=quantity;
    else {selected.Qty=quantity;selected.Unit=unit;cart.Add(selected);}
    suppressLookup=true;code.Clear();suppressLookup=false;suggestions.Visible=false;qty.Value=1;ResetEntryUnit();Render();code.Focus();
   }catch(Exception ex){MessageBox.Show(ex.Message,"Erro ao adicionar");}
  }
  decimal DiscountAmount(){
   decimal gross=cart.Sum(i=>i.Total);
   return Math.Min(gross,discountPercent?Math.Round(gross*discountValue/100m,2,MidpointRounding.AwayFromZero):discountValue);
  }
  decimal FinalAmount(){return cart.Sum(i=>i.Total)-DiscountAmount();}
  void ConfigureDiscount(){
   using(var dlg=new StyledDialogForm{Text="Desconto na venda",Width=440,Height=310,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
    var mode=new ComboBox{Left=20,Top=28,Width=175,DropDownStyle=ComboBoxStyle.DropDownList};
    mode.Items.AddRange(new object[]{"Valor em R$","Porcentagem %"});mode.SelectedIndex=discountPercent?1:0;
    var value=new NumericUpDown{Left=210,Top=28,Width=175,Maximum=10000000,DecimalPlaces=2,Value=discountValue};
    var reason=new ComboBox{Name="amzgDiscountReason",Left=20,Top=85,Width=365,DropDownStyle=ComboBoxStyle.DropDown};
    reason.Items.AddRange(new object[]{"Pagamento à vista","Desconto comercial","Outro motivo"});reason.Text=string.IsNullOrWhiteSpace(discountReason)?"Pagamento à vista":discountReason;
    var preview=new Label{Left=20,Top=130,Width=390,Height=35,Font=new Font("Segoe UI",10,FontStyle.Bold)};
    Action update=()=>{decimal gross=cart.Sum(i=>i.Total);decimal amount=mode.SelectedIndex==1?Math.Round(gross*value.Value/100m,2,MidpointRounding.AwayFromZero):value.Value;preview.Text="Desconto: R$ "+amount.ToString("N2")+" | Total: R$ "+(gross-amount).ToString("N2");preview.ForeColor=amount>=gross?Color.DarkRed:Color.DarkBlue;};
    mode.SelectedIndexChanged+=(sender,args)=>{value.Maximum=mode.SelectedIndex==1?100:10000000;if(value.Value>value.Maximum)value.Value=value.Maximum;update();};
    value.ValueChanged+=(sender,args)=>update();if(mode.SelectedIndex==1)value.Maximum=100;update();
    var apply=new Button{Text="Aplicar desconto",Left=20,Top=195,Width=175,Height=38};
    var cancel=new Button{Text="Cancelar",Left=210,Top=195,Width=175,Height=38};
    apply.Click+=(sender,args)=>{decimal gross=cart.Sum(i=>i.Total);decimal amount=mode.SelectedIndex==1?Math.Round(gross*value.Value/100m,2,MidpointRounding.AwayFromZero):value.Value;if(amount>=gross&&gross>0){MessageBox.Show("O desconto deve ser menor que o total da venda.");return;}discountMode.SelectedIndex=mode.SelectedIndex;discountInput.Value=value.Value;discountValue=value.Value;discountPercent=mode.SelectedIndex==1;discountReason=value.Value>0?reason.Text.Trim():"";Render();dlg.DialogResult=DialogResult.OK;};
    cancel.Click+=(sender,args)=>dlg.Close();dlg.Controls.AddRange(new Control[]{mode,value,reason,preview,apply,cancel});dlg.ShowDialog(this);
   }
  }
  sealed class CartDraftLine {
   public long Id {get;set;}
   public string Barcode {get;set;}
   public string InternalCode {get;set;}
   public string Name {get;set;}
   public decimal Qty {get;set;}
   public decimal Price {get;set;}
   public decimal Cost {get;set;}
   public decimal LineDiscount {get;set;}
   public string Unit {get;set;}
  }
  sealed class CartDraft {
   public List<CartDraftLine> Items {get;set;}
   public string Customer {get;set;}
   public string Payment {get;set;}
   public decimal Received {get;set;}
   public decimal DiscountValue {get;set;}
   public bool DiscountPercent {get;set;}
   public string DiscountReason {get;set;}
   public string SaleDate {get;set;}
   public bool RetroExactTime {get;set;}
  }
  string DraftPath(){
   string key=Path.GetFullPath(db).ToUpperInvariant()+"|"+(manualEntry?"ANOTADAS":"PDV");
   byte[] bytes=SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(key));
   string hash=BitConverter.ToString(bytes).Replace("-","");
   return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "ArmazemGratidaoNovo","Carrinhos",hash+".json");
  }
  void LoadDraft(){
   try{
    string path=DraftPath();
    if(File.Exists(path)){
     var saved=new JavaScriptSerializer().Deserialize<CartDraft>(File.ReadAllText(path,Encoding.UTF8));
     if(saved==null||saved.Items==null)throw new Exception("Arquivo de carrinho incompleto.");
     foreach(var row in saved.Items){
      if(row.Id<=0||row.Qty<=0||row.Price<0||row.Cost<0||string.IsNullOrWhiteSpace(row.Name))
       throw new Exception("Item inválido no carrinho salvo.");
     }
     cart.Clear();
     foreach(var row in saved.Items)cart.Add(new Item{Id=row.Id,Barcode=row.Barcode,InternalCode=row.InternalCode,
       Name=row.Name,Qty=row.Qty,Price=row.Price,Cost=row.Cost,LineDiscount=Math.Max(0,Math.Min(row.LineDiscount,Math.Round(row.Qty*row.Price,2))),Unit=row.Unit??"UN"});
     discountMode.SelectedIndex=saved.DiscountPercent?1:0;
     discountInput.Value=Math.Max(discountInput.Minimum,Math.Min(discountInput.Maximum,saved.DiscountValue));
     discountValue=discountInput.Value;discountPercent=saved.DiscountPercent;discountReason=saved.DiscountReason??"";
     customer.Text=string.IsNullOrWhiteSpace(saved.Customer)?"Consumidor":saved.Customer;
     int paymentIndex=payment.Items.IndexOf(saved.Payment??"");
     if(paymentIndex>=0)payment.SelectedIndex=paymentIndex;
     if(saved.Received>=received.Minimum&&saved.Received<=received.Maximum)received.Value=saved.Received;
     DateTime restoredDate;
     if(manualEntry&&DateTime.TryParseExact(saved.SaleDate,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out restoredDate)
      &&restoredDate>=manualDate.MinDate&&restoredDate<=manualDate.MaxDate)manualDate.Value=restoredDate;
     if(!manualEntry&&DateTime.TryParseExact(saved.SaleDate,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out restoredDate)&&restoredDate.Date<=DateTime.Today){retroSaleDate=restoredDate;retroSaleExactTime=saved.RetroExactTime;UpdateSaleDateButton();}
     if(cart.Count>0)MessageBox.Show("Carrinho não finalizado recuperado: "+cart.Count+" linha(s). Confira os itens antes de finalizar.",
       "Recuperação do carrinho",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    draftReady=true;
   }catch(Exception ex){
    draftReady=false; // Nunca sobrescrever um arquivo anterior que não pôde ser recuperado.
    MessageBox.Show("Não foi possível recuperar o carrinho salvo. O arquivo foi preservado e não será sobrescrito nesta janela.\n"+ex.Message,
     "Proteção do carrinho",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   }
  }
  void SaveDraft(){
   if(!draftReady)return;
   try{
    var snapshot=new CartDraft{
     Items=cart.Select(i=>new CartDraftLine{Id=i.Id,Barcode=i.Barcode,InternalCode=i.InternalCode,
       Name=i.Name,Qty=i.Qty,Price=i.Price,Cost=i.Cost,LineDiscount=i.LineDiscount,Unit=i.Unit}).ToList(),
     Customer=customer.Text,Payment=Convert.ToString(payment.SelectedItem),Received=received.Value,
     DiscountValue=discountValue,DiscountPercent=discountPercent,DiscountReason=discountReason,
     SaleDate=manualEntry?manualDate.Value.ToString("yyyy-MM-dd HH:mm:ss"):retroSaleDate.HasValue?retroSaleDate.Value.ToString("yyyy-MM-dd HH:mm:ss"):"",RetroExactTime=retroSaleExactTime
    };
    string path=DraftPath(),folder=Path.GetDirectoryName(path);
    Directory.CreateDirectory(folder);
    string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{
     File.WriteAllText(temp,new JavaScriptSerializer().Serialize(snapshot),Encoding.UTF8);
     if(File.Exists(path))File.Replace(temp,path,null);
     else File.Move(temp,path);
    }finally{if(File.Exists(temp))File.Delete(temp);}
    draftSaveWarned=false;
   }catch(Exception ex){
    if(!draftSaveWarned){draftSaveWarned=true;MessageBox.Show("Não foi possível salvar automaticamente o carrinho. Não feche o PDV sem resolver o problema.\n"+ex.Message,
      "Falha no salvamento do carrinho",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   }
  }
  void Render() {
   var dt=new DataTable();dt.Columns.Add("Codigo");dt.Columns.Add("Produto");dt.Columns.Add("Quantidade",typeof(decimal));dt.Columns.Add("Unidade");dt.Columns.Add("Preco",typeof(decimal));dt.Columns.Add("Total",typeof(decimal));
   foreach(var i in cart)dt.Rows.Add(i.Barcode,i.Name,i.Qty,i.Unit,i.Price,i.Total);
   grid.DataSource=dt;
   if(grid.Columns.Contains("ExcluirItem"))grid.Columns["ExcluirItem"].DisplayIndex=grid.Columns.Count-1;
   SaveDraft();total.Text=FinalAmount().ToString("N2",CultureInfo.GetCultureInfo("pt-BR"));
   saleStats.Text="Itens: "+cart.Count+"   |   Quantidade total: "+cart.Sum(i=>i.Qty).ToString("0.###",CultureInfo.GetCultureInfo("pt-BR"));
   UpdateChange();
  }
  void UpdateChange(){
   bool cash=Convert.ToString(payment.SelectedItem)=="DINHEIRO";
   changeLabel.Visible=cash;
   received.Enabled=cash;
   if(!cash)return;
   decimal value;
   if(!received.TryValue(out value)){changeLabel.Text="Valor inválido";changeLabel.ForeColor=Color.DarkRed;return;}
   ShowCashDifference(changeLabel,value,FinalAmount());
  }
  static void ShowCashDifference(Label label,decimal value,decimal due){
   decimal difference=value-due;
   label.Text=(difference>=0?"TROCO: R$ ":"FALTA: R$ ")+Math.Abs(difference).ToString("N2",CultureInfo.GetCultureInfo("pt-BR"));
   label.ForeColor=difference>=0?Color.FromArgb(22,75,160):Color.FromArgb(175,25,45);
  }

  void UpdateRegisteredPrice(){
   if(finishingSale){MessageBox.Show("Aguarde finalizar a venda.");return;}
   if(cart.Count==0){MessageBox.Show("Adicione produtos ao carrinho.");return;}
   try{
    using(var conn=Open())
    using(var dialog=new StyledDialogForm{Text="Atualizar preços dos produtos do carrinho",Width=920,Height=590,MinimumSize=new Size(580,350),StartPosition=FormStartPosition.CenterParent}){
     var table=new DataTable();
     table.Columns.Add("ID",typeof(long));table.Columns.Add("Código");table.Columns.Add("Produto");
     table.Columns.Add("Quantidade",typeof(decimal));table.Columns.Add("Preço atual",typeof(decimal));table.Columns.Add("Novo preço",typeof(decimal));
     foreach(var item in cart.GroupBy(x=>x.Id).Select(g=>g.First())){
      using(var query=new SQLiteCommand("SELECT price FROM products WHERE id=@id",conn)){
       query.Parameters.AddWithValue("@id",item.Id);
       var value=query.ExecuteScalar();if(value==null||value==DBNull.Value)throw new Exception("Produto não encontrado: "+item.Name);
       table.Rows.Add(item.Id,item.Barcode,item.Name,cart.Where(x=>x.Id==item.Id).Sum(x=>x.Qty),Dec(value),Dec(value));
      }
     }
     // Criar as colunas antes de vincular o DataTable: em WinForms antigo
     // AutoGenerateColumns pode ocorrer só quando o controle ganha BindingContext.
     var list=new DataGridView{Dock=DockStyle.Fill,AutoGenerateColumns=false,
      AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,
      AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,ScrollBars=ScrollBars.Both};
     foreach(DataColumn dataColumn in table.Columns){
      var col=new DataGridViewTextBoxColumn{
       Name=dataColumn.ColumnName,HeaderText=dataColumn.ColumnName,
       DataPropertyName=dataColumn.ColumnName,ReadOnly=dataColumn.ColumnName!="Novo preço"
      };
      if(dataColumn.ColumnName=="ID")col.Visible=false;
      if(dataColumn.ColumnName=="Preço atual"||dataColumn.ColumnName=="Novo preço")col.DefaultCellStyle.Format="N2";
      if(dataColumn.ColumnName=="Novo preço")col.DefaultCellStyle.BackColor=Color.FromArgb(255,250,220);
      list.Columns.Add(col);
     }
     list.DataSource=table;
     var note=new Label{Text="Altere somente a coluna NOVO PREÇO. Os preços serão atualizados no cadastro e na venda atual, sem modificar vendas anteriores.",Dock=DockStyle.Top,Height=52,Padding=new Padding(12),Font=new Font("Segoe UI",10,FontStyle.Bold)};
     var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=60,Padding=new Padding(10)};
     var save=new Button{Text="Salvar preços alterados",Width=220,Height=37,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
     var cancel=new Button{Text="Cancelar",Width=120,Height=37};
     bar.Controls.Add(save);bar.Controls.Add(cancel);cancel.Click+=(sender,args)=>dialog.Close();
     save.Click+=(sender,args)=>{
      try{
       list.EndEdit();
       var changes=new List<Tuple<long,decimal,decimal>>();
       foreach(DataRow row in table.Rows){
        decimal previous=Convert.ToDecimal(row["Preço atual"]),next;
        if(!decimal.TryParse(Convert.ToString(row["Novo preço"]),NumberStyles.Number,CultureInfo.CurrentCulture,out next)&&!decimal.TryParse(Convert.ToString(row["Novo preço"]),NumberStyles.Number,CultureInfo.InvariantCulture,out next))throw new Exception("Preço inválido: "+row["Produto"]);
        if(next<=0||next>99999999)throw new Exception("Preço fora do limite: "+row["Produto"]);
        if(next!=previous)changes.Add(Tuple.Create(Convert.ToInt64(row["ID"]),previous,next));
       }
       if(changes.Count==0){MessageBox.Show("Nenhum preço foi alterado.");return;}
       if(MessageBox.Show("Confirmar alteração de "+changes.Count+" produto(s) no cadastro e no carrinho?","Confirmar preços",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
       string backup=db+".antes-alterar-precos-pdv-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
       using(var dest=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){dest.Open();conn.BackupDatabase(dest,"main","main",-1,null,0);}
       using(var tx=conn.BeginTransaction()){
        using(var create=new SQLiteCommand("CREATE TABLE IF NOT EXISTS product_price_audit(id INTEGER PRIMARY KEY AUTOINCREMENT,product_id INTEGER NOT NULL,previous_price NUMERIC NOT NULL,new_price NUMERIC NOT NULL,changed_at TEXT NOT NULL,origin TEXT NOT NULL)",conn,tx))create.ExecuteNonQuery();
        foreach(var change in changes){
         using(var update=new SQLiteCommand("UPDATE products SET price=@new WHERE id=@id AND price=@old",conn,tx)){
          update.Parameters.AddWithValue("@new",change.Item3);update.Parameters.AddWithValue("@id",change.Item1);update.Parameters.AddWithValue("@old",change.Item2);
          if(update.ExecuteNonQuery()!=1)throw new Exception("Preço mudou em outra tela. Nenhum preço desta operação foi gravado.");
         }
         using(var audit=new SQLiteCommand("INSERT INTO product_price_audit(product_id,previous_price,new_price,changed_at,origin) VALUES(@id,@old,@new,@date,'PDV')",conn,tx)){
          audit.Parameters.AddWithValue("@id",change.Item1);audit.Parameters.AddWithValue("@old",change.Item2);audit.Parameters.AddWithValue("@new",change.Item3);
          audit.Parameters.AddWithValue("@date",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));audit.ExecuteNonQuery();
         }
        }
        tx.Commit();
       }
       foreach(var item in cart){
        var change=changes.FirstOrDefault(x=>x.Item1==item.Id);
        if(change!=null)item.Price=change.Item3;
       }
       Render();dialog.DialogResult=DialogResult.OK;dialog.Close();
       MessageBox.Show(changes.Count+" preço(s) atualizados no cadastro e no carrinho. Novo total: R$ "+FinalAmount().ToString("N2"));
      }catch(Exception ex){MessageBox.Show("Preços não atualizados: "+ex.Message,"Atualização de preços",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
     };
     dialog.Controls.Add(list);dialog.Controls.Add(note);dialog.Controls.Add(bar);dialog.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível abrir os preços do carrinho: "+ex.Message);}
  }

  // Editor em grade: mostra todo o cadastro e altera somente as linhas modificadas.
  // O estoque nunca e alterado aqui: entradas e correcoes devem usar o modulo Estoque.
  void EditAllStockInPdv(){
   if(!manualEntry)return;
   try{
    var data=new DataTable();
    data.Columns.Add("ID",typeof(long));data.Columns.Add("Codigo interno");data.Columns.Add("Codigo de barras");data.Columns.Add("Descricao");
    data.Columns.Add("Estoque",typeof(decimal));data.Columns.Add("Custo",typeof(decimal));
    data.Columns.Add("Preco",typeof(decimal));data.Columns.Add("Qtd. venda",typeof(decimal));data.Columns.Add("Total venda",typeof(decimal),"[Preco] * [Qtd. venda]");
    using(var cn=Open())
    using(var cmd=new SQLiteCommand("SELECT id,internal_code,barcode,name,stock,cost,price FROM products ORDER BY name COLLATE NOCASE,id",cn))
    using(var rd=cmd.ExecuteReader())while(rd.Read()){
     long id=Convert.ToInt64(rd["id"]);
     data.Rows.Add(id,Convert.ToString(rd["internal_code"]),Convert.ToString(rd["barcode"]),Convert.ToString(rd["name"]),
      Dec(rd["stock"]),Dec(rd["cost"]),Dec(rd["price"]),cart.Where(x=>x.Id==id).Sum(x=>x.Qty));
    }
    data.AcceptChanges();
    using(var dialog=new StyledDialogForm{Text="Lançamento rapido | Editar todos os produtos",Width=1100,Height=700,StartPosition=FormStartPosition.CenterParent}){
     var table=new DataGridView{Dock=DockStyle.Fill,DataSource=data,AllowUserToAddRows=false,
      AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells,
      SelectionMode=DataGridViewSelectionMode.CellSelect,BackgroundColor=Color.White};
     // A vinculacao do DataTable pode criar colunas somente depois da montagem do controle.
     // Configurar apenas colunas existentes, evitando NullReferenceException no Windows 8.
     Action configureColumns=()=>{
      foreach(string name in new[]{"ID","Estoque","Total venda"})
       if(table.Columns.Contains(name))table.Columns[name].ReadOnly=true;
      if(table.Columns.Contains("ID"))table.Columns["ID"].Visible=false;
      table.ColumnHeadersVisible=true;
      table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
      table.ColumnHeadersHeight=42;
      table.EnableHeadersVisualStyles=false;
      table.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9,FontStyle.Bold);
      table.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.True;
      if(table.Columns.Contains("Codigo de barras"))table.Columns["Codigo de barras"].MinimumWidth=150;
      if(table.Columns.Contains("Codigo interno"))table.Columns["Codigo interno"].MinimumWidth=105;
      if(table.Columns.Contains("Descricao"))table.Columns["Descricao"].MinimumWidth=290;
     };
     table.DataBindingComplete+=(sender,args)=>configureColumns();
     configureColumns();
     var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,WrapContents=false};
     var save=new Button{Text="SALVAR ALTERACOES",Width=190,Height=38,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
     var cancel=new Button{Text="CANCELAR",Width=125,Height=38};
     var hint=new Label{Text="Codigo interno, codigo de barras, descricao, custo, preco e quantidade editaveis. Estoque e total visiveis. Nada e vendido ate finalizar.",Dock=DockStyle.Top,Height=36};
     save.Click+=(sender,args)=>{
      try{
       table.EndEdit();
       var changed=data.Rows.Cast<DataRow>().Where(x=>x.RowState==DataRowState.Modified).ToList();
       var updates=new List<Tuple<long,decimal,decimal,decimal,string,string,string>>();
       foreach(DataRow row in changed){
        long id=Convert.ToInt64(row["ID"]);
        decimal cost=Convert.ToDecimal(row["Custo"]),price=Convert.ToDecimal(row["Preco"]),amount=Convert.ToDecimal(row["Qtd. venda"]);
        if(cost<0||price<=0||amount<0||amount>999999)throw new Exception("Valor invalido: "+row["Descricao"]);
        string barcode=Convert.ToString(row["Codigo de barras"]).Trim(),internalCode=Convert.ToString(row["Codigo interno"]).Trim(),description=Convert.ToString(row["Descricao"]).Trim();
        if(description.Length==0)throw new Exception("Descricao obrigatoria.");
        updates.Add(Tuple.Create(id,cost,price,amount,barcode,internalCode,description));
       }
       foreach(var u in updates){
        var row=data.Rows.Cast<DataRow>().First(x=>Convert.ToInt64(x["ID"])==u.Item1);
        if(u.Item4>Convert.ToDecimal(row["Estoque"]))
         throw new Exception("Estoque insuficiente para "+row["Descricao"]+". Atualize pelo modulo Estoque.");
       }
       using(var cn=Open()){
        // Backup integral antes de qualquer alteracao cadastral.
        string backup=db+".antes-editar-todos-pdv-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
        using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){
         copy.Open();cn.BackupDatabase(copy,"main","main",-1,null,0);
        }
        using(var tx=cn.BeginTransaction()){
         foreach(var u in updates){
          using(var cmd=new SQLiteCommand("UPDATE products SET cost=@cost,price=@price,barcode=@barcode,internal_code=@internal,name=@name WHERE id=@id",cn,tx)){
           cmd.Parameters.AddWithValue("@cost",u.Item2);cmd.Parameters.AddWithValue("@price",u.Item3);
           cmd.Parameters.AddWithValue("@id",u.Item1);
           cmd.Parameters.AddWithValue("@barcode",u.Item5);cmd.Parameters.AddWithValue("@internal",u.Item6);cmd.Parameters.AddWithValue("@name",u.Item7);
           if(cmd.ExecuteNonQuery()!=1)throw new Exception("Produto nao encontrado: "+u.Item1);
          }
         }
         tx.Commit();
        }
       }
       foreach(var u in updates){
        var row=data.Rows.Cast<DataRow>().First(x=>Convert.ToInt64(x["ID"])==u.Item1);
        var current=cart.FirstOrDefault(x=>x.Id==u.Item1);
        if(u.Item4==0){cart.RemoveAll(x=>x.Id==u.Item1);continue;}

        if(current!=null){current.Qty=u.Item4;current.Price=u.Item3;current.Cost=u.Item2;current.Name=u.Item7;current.InternalCode=u.Item6;current.Barcode=u.Item5;}
        else cart.Add(new Item{Id=u.Item1,InternalCode=u.Item6,Barcode=u.Item5,
         Name=u.Item7,Qty=u.Item4,Price=u.Item3,Cost=u.Item2});
       }
       Render();LoadStockInPdv();dialog.DialogResult=DialogResult.OK;
      }catch(Exception ex){MessageBox.Show("Alteracoes nao concluidas: "+ex.Message,"Conferencia",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
     };
     cancel.Click+=(sender,args)=>dialog.DialogResult=DialogResult.Cancel;
     bar.Controls.Add(save);bar.Controls.Add(cancel);
     dialog.Controls.Add(table);dialog.Controls.Add(bar);dialog.Controls.Add(hint);
     dialog.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Erro ao abrir produtos: "+ex.Message,"Lançamento rapido",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
  void ChooseEditAction(){
   if(manualEntry&&stockViewOpen){EditAllStockInPdv();return;}
   using(var dialog=new StyledDialogForm{Text="PDV | Editar produto",Width=430,Height=185,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.White}){
    var hint=new Label{Text="O que deseja alterar?",Left=18,Top=17,Width=380,Height=28,Font=new Font("Segoe UI",11,FontStyle.Bold)};
    var item=new Button{Text="Quantidade / preço desta venda",Left=18,Top=62,Width=187,Height=48,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
    var registered=new Button{Text="Preço cadastrado do produto",Left=214,Top=62,Width=187,Height=48,BackColor=Color.FromArgb(31,104,172),ForeColor=Color.White};
    item.Click+=(s,e)=>{dialog.Close();EditSelected();};
    registered.Click+=(s,e)=>{dialog.Close();UpdateRegisteredPrice();};
    dialog.Controls.AddRange(new Control[]{hint,item,registered});dialog.ShowDialog(this);
   }
  }
  sealed class CartEditLine {
   public Item Item;public string Name,Unit;public decimal Qty,Price,Discount;public bool UpdatePrice;
   public decimal Gross {get{return Math.Round(Qty*Price,2,MidpointRounding.AwayFromZero);}}
  }
  void EditCartProducts(){
   if(finishingSale)return;
   if(cart.Count==0){MessageBox.Show("Adicione produtos ao carrinho.");return;}
   try{
    var original=cart.ToList();
    var registered=new Dictionary<long,Tuple<string,decimal>>();
    using(var conn=Open())foreach(var item in original.GroupBy(x=>x.Id).Select(g=>g.First())){
     using(var q=new SQLiteCommand("SELECT name,price FROM products WHERE id=@id",conn)){
      q.Parameters.AddWithValue("@id",item.Id);
      using(var rd=q.ExecuteReader()){
       if(!rd.Read())throw new Exception("Produto não encontrado: "+item.Name);
       registered[item.Id]=Tuple.Create(Convert.ToString(rd[0]),Dec(rd[1]));
      }
     }
    }
    using(var dlg=new StyledDialogForm{Text="Editar produto da venda",Width=1250,Height=690,MinimumSize=new Size(740,450),StartPosition=FormStartPosition.CenterParent,BackColor=Color.White}){
     var table=new DataGridView{Name="amzgEditCartGrid",Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.CellSelect,MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,ScrollBars=ScrollBars.Both,EditMode=DataGridViewEditMode.EditOnEnter,BackgroundColor=Color.White};
     string[] fields={"Codigo","Interno","Produto","Unidade","Quantidade","Preco","Tipo","Desconto","Total","PrecoCadastro","AtualizarCadastro"};
     string[] titles={"Código de barras","Cód. interno","Descrição do produto","Un.","Quantidade","Preço nesta venda (R$)","Desconto R$/%","Valor desconto","Total (R$)","Preço cadastrado (R$)","Atualizar cadastro"};
     int[] min={105,60,145,42,65,94,74,78,76,96,95};float[] weights={12,6,21,5,7,10,8,8,8,10,10};
     for(int i=0;i<fields.Length;i++){
      DataGridViewColumn col;
      if(i==10){col=new DataGridViewCheckBoxColumn{ThreeState=false};}
      else if(i==3||i==6){
       var combo=new DataGridViewComboBoxColumn{DisplayStyle=DataGridViewComboBoxDisplayStyle.DropDownButton,FlatStyle=FlatStyle.Flat};
       combo.Items.AddRange(i==3?new object[]{"UN","KG"}:new object[]{"R$","%"});col=combo;
      }else col=new DataGridViewTextBoxColumn();
      col.Name=fields[i];col.HeaderText=titles[i];col.MinimumWidth=min[i];col.FillWeight=weights[i];col.SortMode=DataGridViewColumnSortMode.NotSortable;
      col.ReadOnly=i==0||i==1||i==8||i==9;
      if(!col.ReadOnly)col.DefaultCellStyle.BackColor=Color.FromArgb(255,250,225);
      if(i==4)col.DefaultCellStyle.Format="0.###";
      if(i==5||i==7||i==8||i==9)col.DefaultCellStyle.Format="N2";
      table.Columns.Add(col);
     }
     table.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;table.ColumnHeadersVisible=true;table.ColumnHeadersHeight=56;table.RowTemplate.Height=30;
     foreach(var item in original)table.Rows.Add(item.Barcode,item.InternalCode,item.Name,item.Unit,item.Qty,item.Price,"R$",item.LineDiscount,item.Total,registered[item.Id].Item2,false);
     var hint=new Label{Text="Preço alterado vale somente nesta venda (inclusive fiado). Marque Atualizar cadastro apenas para mudar o preço definitivo. Descrição continua atualizando o cadastro.",Dock=DockStyle.Top,Height=52,Padding=new Padding(9),Font=new Font("Segoe UI",10,FontStyle.Bold)};
     var footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,WrapContents=false,Padding=new Padding(8,4,4,4)};
     var save=new Button{Name="amzgEditCartSave",Text="Salvar alterações",Width=185,Height=36,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
     var cancel=new Button{Text="Cancelar",Width=110,Height=36,DialogResult=DialogResult.Cancel};
     var summary=new Label{Name="amzgEditCartTotal",AutoSize=true,Padding=new Padding(12,9,0,0),Font=new Font("Segoe UI",12,FontStyle.Bold)};
     footer.Controls.Add(save);footer.Controls.Add(cancel);footer.Controls.Add(summary);
     Func<DataGridViewRow,string,decimal> number=(row,key)=>{
      object v=row.Cells[key].Value;
      if(v is decimal)return (decimal)v;
      decimal n;if(!decimal.TryParse(Convert.ToString(v),NumberStyles.Number,CultureInfo.CurrentCulture,out n))throw new Exception("Valor inválido em "+key+".");
      return n;
     };
     Func<DataGridViewRow,decimal> gross=row=>Math.Round(number(row,"Quantidade")*number(row,"Preco"),2,MidpointRounding.AwayFromZero);
     Func<DataGridViewRow,decimal> amount=row=>Convert.ToString(row.Cells["Tipo"].Value)=="%"?Math.Round(gross(row)*number(row,"Desconto")/100m,2,MidpointRounding.AwayFromZero):number(row,"Desconto");
     bool refreshing=false;
     Action refresh=()=>{
      if(refreshing)return;refreshing=true;
      try{
       decimal net=0m;
       foreach(DataGridViewRow row in table.Rows){decimal value=gross(row)-amount(row);row.Cells["Total"].Value=value;net+=value;}
       decimal general=discountPercent?Math.Round(net*discountValue/100m,2,MidpointRounding.AwayFromZero):discountValue;
       summary.Text="Total da venda: R$ "+Math.Max(0,net-Math.Min(net,general)).ToString("N2",CultureInfo.GetCultureInfo("pt-BR"));
      }catch{summary.Text="Confira os valores informados.";}finally{refreshing=false;}
     };
     table.CellValueChanged+=(sender,args)=>{if(args.RowIndex>=0&&args.ColumnIndex>=0&&table.Columns[args.ColumnIndex].Name!="Total")refresh();};
     table.CurrentCellDirtyStateChanged+=(sender,args)=>{if(table.IsCurrentCellDirty&&(table.CurrentCell is DataGridViewComboBoxCell||table.CurrentCell is DataGridViewCheckBoxCell))table.CommitEdit(DataGridViewDataErrorContexts.Commit);};
     table.DataError+=(sender,args)=>{args.ThrowException=false;};
     refresh();
     save.Click+=(sender,args)=>{
      try{
       if(!table.EndEdit())throw new Exception("Corrija a célula em edição.");
       var edits=new List<CartEditLine>();
       for(int i=0;i<table.Rows.Count;i++){
        var row=table.Rows[i];var item=original[i];
        string name=Convert.ToString(row.Cells["Produto"].Value).Trim(),unit=Convert.ToString(row.Cells["Unidade"].Value);
        decimal qtyNew=number(row,"Quantidade"),price=number(row,"Preco"),discount=number(row,"Desconto");
        if(name.Length==0||qtyNew<=0||qtyNew>999999m||Math.Round(qtyNew,3)!=qtyNew||price<=0||price>99999999m||Math.Round(price,2)!=price||discount<0||(unit!="UN"&&unit!="KG")||(unit=="UN"&&qtyNew!=decimal.Truncate(qtyNew)))throw new Exception("Quantidade, unidade, descrição ou preço inválido: "+name);
        if(Convert.ToString(row.Cells["Tipo"].Value)=="%"&&discount>100m)throw new Exception("Desconto percentual inválido: "+name);
        decimal d=amount(row);
        if(d>=gross(row))throw new Exception("O desconto deve ser menor que o total do produto: "+name);
        edits.Add(new CartEditLine{Item=item,Name=name,Unit=unit,Qty=qtyNew,Price=price,Discount=d,UpdatePrice=Convert.ToBoolean(row.Cells["AtualizarCadastro"].Value??false)});
       }
       var changes=new Dictionary<long,Tuple<string,decimal>>();
       foreach(var group in edits.GroupBy(x=>x.Item.Id)){
        var names=group.Where(x=>x.Name!=x.Item.Name).Select(x=>x.Name).Distinct().ToList();
        var prices=group.Where(x=>x.UpdatePrice).Select(x=>x.Price).Distinct().ToList();
        if(names.Count>1||prices.Count>1)throw new Exception("Use a mesma descrição e preço para linhas do mesmo produto.");
        if(group.Select(x=>x.Unit).Distinct().Count()>1)throw new Exception("Use uma única unidade para "+group.First().Name);
        var old=registered[group.Key];
        if(names.Count>0||prices.Count>0){
         var next=Tuple.Create(names.Count>0?names[0]:old.Item1,prices.Count>0?prices[0]:old.Item2);
         foreach(var entry in group){
          if(names.Count>0)entry.Name=next.Item1;
          if(entry.Discount>=entry.Gross)throw new Exception("Confira o desconto de "+entry.Name);
         }
         if(next.Item1!=old.Item1||next.Item2!=old.Item2)changes[group.Key]=next;
        }
       }
       using(var conn=Open()){
        if(changes.Count>0){
         string backup=db+".antes-editar-carrinho-pdv-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
         using(var copy=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){copy.Open();conn.BackupDatabase(copy,"main","main",-1,null,0);}
        }
        using(var tx=conn.BeginTransaction()){
         foreach(var group in edits.GroupBy(x=>x.Item.Id)){
          using(var q=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",conn,tx)){
           q.Parameters.AddWithValue("@id",group.Key);object value=q.ExecuteScalar();
           if(value==null||value==DBNull.Value)throw new Exception("Produto não encontrado.");
           if(group.Sum(x=>x.Qty)>Dec(value)&&group.Sum(x=>x.Qty)>group.Sum(x=>x.Item.Qty))throw new Exception("Estoque insuficiente para "+group.First().Name+". Confira o estoque antes de aumentar a quantidade.");
          }
         }
         foreach(var change in changes){
          var old=registered[change.Key];var next=change.Value;
          using(var q=new SQLiteCommand("UPDATE products SET name=@name,price=@price WHERE id=@id AND name=@oldName AND price=@oldPrice",conn,tx)){
           q.Parameters.AddWithValue("@name",next.Item1);q.Parameters.AddWithValue("@price",next.Item2);q.Parameters.AddWithValue("@id",change.Key);q.Parameters.AddWithValue("@oldName",old.Item1);q.Parameters.AddWithValue("@oldPrice",old.Item2);
           if(q.ExecuteNonQuery()!=1)throw new Exception("Cadastro mudou em outra janela. Reabra o editor.");
          }
          if(old.Item2!=next.Item2){
           using(var q=new SQLiteCommand("CREATE TABLE IF NOT EXISTS product_price_audit(id INTEGER PRIMARY KEY AUTOINCREMENT,product_id INTEGER NOT NULL,previous_price NUMERIC NOT NULL,new_price NUMERIC NOT NULL,changed_at TEXT NOT NULL,origin TEXT NOT NULL)",conn,tx))q.ExecuteNonQuery();
           using(var q=new SQLiteCommand("INSERT INTO product_price_audit(product_id,previous_price,new_price,changed_at,origin) VALUES(@id,@old,@new,datetime('now','localtime'),'PDV')",conn,tx)){
            q.Parameters.AddWithValue("@id",change.Key);q.Parameters.AddWithValue("@old",old.Item2);q.Parameters.AddWithValue("@new",next.Item2);q.ExecuteNonQuery();
           }
          }
         }
         tx.Commit();
        }
       }
       foreach(var entry in edits){entry.Item.Name=entry.Name;entry.Item.Price=entry.Price;entry.Item.Qty=entry.Qty;entry.Item.Unit=entry.Unit;entry.Item.LineDiscount=entry.Discount;}
       Render();dlg.DialogResult=DialogResult.OK;
      }catch(Exception ex){MessageBox.Show(dlg,"Alterações não gravadas: "+ex.Message,"Editar produtos",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
     };
     dlg.CancelButton=cancel;
     var layout=new TableLayoutPanel{Name="amzgEditCartLayout",Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(6)};
     layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
     layout.RowStyles.Add(new RowStyle(SizeType.Absolute,56));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
     hint.Dock=DockStyle.Fill;footer.Dock=DockStyle.Fill;table.Dock=DockStyle.Fill;
     layout.Controls.Add(hint,0,0);layout.Controls.Add(table,0,1);layout.Controls.Add(footer,0,2);
     dlg.Controls.Add(layout);
     int selected=grid.CurrentRow==null?0:Math.Max(0,grid.CurrentRow.Index);
     dlg.Shown+=(sender,args)=>{if(selected<table.Rows.Count){table.CurrentCell=table.Rows[selected].Cells["Quantidade"];table.Focus();}};
     dlg.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Não foi possível abrir o editor: "+ex.Message);}
  }
  void EditSelected(){
   if(!manualEntry){EditCartProducts();return;}
   if(grid.CurrentRow==null||grid.CurrentRow.Index<0||grid.CurrentRow.Index>=cart.Count){MessageBox.Show("Selecione um produto do carrinho.");return;}
   var item=cart[grid.CurrentRow.Index];
   try{
    decimal registeredPrice;string registeredName;
    using(var conn=Open())using(var q=new SQLiteCommand("SELECT price,name FROM products WHERE id=@id",conn)){
     q.Parameters.AddWithValue("@id",item.Id);
     using(var rd=q.ExecuteReader()){if(!rd.Read())throw new Exception("Produto não encontrado.");registeredPrice=Dec(rd[0]);registeredName=Convert.ToString(rd[1]);}
    }
    using(var dialog=new StyledDialogForm{Text="Editar produto da venda",Width=540,Height=440,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
     var codeLabel=new Label{Text="Código: "+item.Barcode+" | Interno: "+item.InternalCode+" | "+item.Unit,Left=18,Top=15,Width=490,Height=25};
     var nameLabel=new Label{Text="Descrição do produto",Left=18,Top=44,Width=480,Height=22};
     var nameInput=new TextBox{Name="amzgEditName",Text=item.Name,Left=18,Top=66,Width=490,Font=new Font("Segoe UI",11)};
     var quantityLabel=new Label{Text="Quantidade",Left=18,Top=103,Width=230};
     var quantityInput=new NumericUpDown{Name="amzgEditQty",Left=18,Top=126,Width=230,DecimalPlaces=3,Minimum=0.001M,Maximum=999999,Value=item.Qty,Font=new Font("Segoe UI",14)};
     var priceLabel=new Label{Text="Preço unitário (R$)",Left=267,Top=103,Width=240};
     var priceInput=new NumericUpDown{Name="amzgEditPrice",Left=267,Top=126,Width=241,DecimalPlaces=2,Minimum=0,Maximum=99999999,Value=item.Price,Font=new Font("Segoe UI",14)};
     var note=new Label{Text="Preço e descrição alterados serão gravados no cadastro.",Left=18,Top=165,Width=490,Height=27};
     var toggle=new Button{Text="Desconto neste produto",Left=18,Top=195,Width=490,Height=30};
     var mode=new ComboBox{Left=18,Top=232,Width=230,DropDownStyle=ComboBoxStyle.DropDownList,Visible=false};
     mode.Items.AddRange(new object[]{"Valor em R$","Porcentagem %"});mode.SelectedIndex=0;
     var disc=new NumericUpDown{Name="amzgEditDiscount",Left=267,Top=232,Width=241,DecimalPlaces=2,Maximum=99999999,Value=Math.Min(99999999,item.LineDiscount),Visible=false};
     toggle.Click+=(s,e)=>{mode.Visible=disc.Visible=!disc.Visible;};
     var preview=new Label{Left=18,Top=270,Width=490,Height=48,Font=new Font("Segoe UI",13,FontStyle.Bold)};
     Func<decimal> gross=()=>Math.Round(quantityInput.Value*priceInput.Value,2,MidpointRounding.AwayFromZero);
     Func<decimal> amount=()=>mode.SelectedIndex==1?Math.Round(gross()*disc.Value/100m,2,MidpointRounding.AwayFromZero):disc.Value;
     Action update=()=>preview.Text="Desconto: R$ "+amount().ToString("N2")+" | Total: R$ "+Math.Max(0,gross()-amount()).ToString("N2");
     mode.SelectedIndexChanged+=(s,e)=>{disc.Maximum=mode.SelectedIndex==1?100:99999999;update();};
     quantityInput.ValueChanged+=(s,e)=>update();priceInput.ValueChanged+=(s,e)=>update();disc.ValueChanged+=(s,e)=>update();update();
     var save=new Button{Name="amzgEditSave",Text="Salvar alterações",Left=18,Top=330,Width=240,Height=38};
     var cancel=new Button{Text="Cancelar",Left=267,Top=330,Width=241,Height=38,DialogResult=DialogResult.Cancel};
     save.Click+=(s,e)=>{if(string.IsNullOrWhiteSpace(nameInput.Text)||amount()>=gross()){MessageBox.Show("Confira a descrição e o desconto: o total do produto deve ser maior que zero.");return;}dialog.DialogResult=DialogResult.OK;};
     dialog.Controls.AddRange(new Control[]{codeLabel,nameLabel,nameInput,quantityLabel,quantityInput,priceLabel,priceInput,note,toggle,mode,disc,preview,save,cancel});
     dialog.AcceptButton=save;dialog.CancelButton=cancel;
     if(dialog.ShowDialog(this)!=DialogResult.OK)return;
     decimal available;
     using(var connection=Open())using(var cmd=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",connection)){
      cmd.Parameters.AddWithValue("@id",item.Id);
      var value=cmd.ExecuteScalar();if(value==null||value==DBNull.Value)throw new Exception("Produto não encontrado no estoque.");
      available=Dec(value);
     }
     decimal required=quantityInput.Value+cart.Where(x=>x.Id==item.Id && !object.ReferenceEquals(x,item)).Sum(x=>x.Qty);
     if(required>available){
      if(!AdjustEmptyStock(item,available,required))return;
      using(var refreshed=Open())
      using(var check=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",refreshed)){
       check.Parameters.AddWithValue("@id",item.Id);
       var refreshedValue=check.ExecuteScalar();
       if(refreshedValue==null||refreshedValue==DBNull.Value)throw new Exception("Produto não encontrado após conferência.");
       available=Dec(refreshedValue);
      }
      if(required>available){MessageBox.Show("Estoque ainda insuficiente. Disponível: "+available.ToString("N3"));return;}
     }
     decimal newPrice=priceInput.Value;string newName=nameInput.Text.Trim();
     if(newPrice!=item.Price||newName!=item.Name){
      using(var conn=Open()){
       string backup=db+".antes-editar-produto-pdv-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db";
       using(var dest=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=backup}.ToString())){dest.Open();conn.BackupDatabase(dest,"main","main",-1,null,0);}
       using(var tx=conn.BeginTransaction()){
        using(var q=new SQLiteCommand("UPDATE products SET price=@price,name=@name WHERE id=@id AND price=@old AND name=@oldName",conn,tx)){
         q.Parameters.AddWithValue("@price",newPrice==item.Price?registeredPrice:newPrice);q.Parameters.AddWithValue("@name",newName==item.Name?registeredName:newName);q.Parameters.AddWithValue("@id",item.Id);q.Parameters.AddWithValue("@old",registeredPrice);q.Parameters.AddWithValue("@oldName",registeredName);
         if(q.ExecuteNonQuery()!=1)throw new Exception("Cadastro alterado em outra janela. Abra novamente o produto.");
        }
        if(newPrice!=item.Price&&newPrice!=registeredPrice){
         using(var q=new SQLiteCommand("CREATE TABLE IF NOT EXISTS product_price_audit(id INTEGER PRIMARY KEY AUTOINCREMENT,product_id INTEGER NOT NULL,previous_price NUMERIC NOT NULL,new_price NUMERIC NOT NULL,changed_at TEXT NOT NULL,origin TEXT NOT NULL)",conn,tx))q.ExecuteNonQuery();
         using(var q=new SQLiteCommand("INSERT INTO product_price_audit(product_id,previous_price,new_price,changed_at,origin) VALUES(@id,@old,@new,datetime('now','localtime'),'PDV')",conn,tx)){q.Parameters.AddWithValue("@id",item.Id);q.Parameters.AddWithValue("@old",registeredPrice);q.Parameters.AddWithValue("@new",newPrice);q.ExecuteNonQuery();}
        }
        tx.Commit();
       }
      }
     }
     item.Qty=quantityInput.Value;item.Price=newPrice;item.Name=newName;item.LineDiscount=amount();
     Render();
    }
   }catch(Exception ex){MessageBox.Show(ex.Message,"Não foi possível editar o item");}
  }
  void StartNewSale(){
   if(finishingSale)return;
   if(cart.Count>0&&MessageBox.Show("Iniciar nova venda e limpar a venda em andamento? Nenhuma venda registrada será excluída.","Nova venda",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   ResetSaleDate();cart.Clear();paymentPreselected=false;payment.SelectedIndex=0;customer.Text="Consumidor";
   discountMode.SelectedIndex=0;discountInput.Value=0;discountValue=0;discountPercent=false;discountReason="";
   code.Clear();qty.Value=1;ResetEntryUnit();received.Value=0;Render();code.Focus();
  }
  void ClearCart(){
   if(cart.Count==0){MessageBox.Show("O carrinho já está vazio.");return;}
   if(MessageBox.Show("Remover todos os itens desta venda em andamento? Nenhuma venda registrada será excluída.","Confirmar limpeza",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   ResetSaleDate();cart.Clear();paymentPreselected=false;discountMode.SelectedIndex=0;discountInput.Value=0;discountValue=0;discountPercent=false;discountReason="";code.Clear();qty.Value=1;ResetEntryUnit();received.Value=0;Render();code.Focus();
  }
  void RemoveSelected(){if(grid.CurrentRow==null)return;int n=grid.CurrentRow.Index;if(n>=0&&n<cart.Count){cart.RemoveAt(n);Render();}}
  static void RequireColumns(SQLiteConnection conn,string table,params string[] required) {
   var existing=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
   using(var cmd=new SQLiteCommand("PRAGMA table_info("+table+")",conn))
   using(var reader=cmd.ExecuteReader())while(reader.Read())existing.Add(Convert.ToString(reader["name"]));
   foreach(var column in required)if(!existing.Contains(column))
    throw new Exception("Banco incompatível para gravar venda: coluna "+table+"."+column+" ausente. Nenhum registro foi alterado.");
  }
  void ValidateSaleSchema(SQLiteConnection conn,string method) {
   RequireColumns(conn,"sales","id","customer_name","payment_method","gross_total","total_cost","net_profit","profit_reserve_10","created_at");
   RequireColumns(conn,"sale_items","sale_id","product_id","barcode","name","quantity","unit_price","unit_cost","total");
   RequireColumns(conn,"products","id","stock");
   RequireColumns(conn,"stock_audit_log","product_id","product_name","barcode","event_type","quantity_before","quantity_after","quantity_delta","reference_type","reference_id","reason");
   if(method!="FIADO")RequireColumns(conn,"sale_payments","sale_id","payment_method","amount");
   // O saldo parcial depende desta tabela; não iniciar a gravação se ela não existir.
   if(method=="FIADO")RequireColumns(conn,"credit_payments","sale_id","amount","payment_method","paid_at","note");
  }
  // Valores lidos do texto a cada tecla, sem depender de sair do campo.
  static bool TrySplitAmount(string text,out decimal value){
   value=0m;
   string input=(text??"").Trim();
   if(input.Length==0)return true;
   var br=CultureInfo.GetCultureInfo("pt-BR");
   if(System.Text.RegularExpressions.Regex.IsMatch(input,@"^\d+(,\d{0,2})?$")||
      System.Text.RegularExpressions.Regex.IsMatch(input,@"^\d{1,3}(\.\d{3})+(,\d{0,2})?$")){
    if(!decimal.TryParse(input,NumberStyles.AllowDecimalPoint|NumberStyles.AllowThousands,br,out value))return false;
   }else if(System.Text.RegularExpressions.Regex.IsMatch(input,@"^\d+\.\d{1,2}$")){
    if(!decimal.TryParse(input,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value))return false;
   }else return false;
   return value>=0&&value<=99999999m&&Math.Round(value,2)==value;
  }
  List<KeyValuePair<string,decimal>> SelectSplitPayments(decimal amount){
   var methods=paymentLeft.Concat(paymentMiddle).Concat(paymentRight.Where(x=>x!="DIVIDIDO")).ToArray();
   var br=CultureInfo.GetCultureInfo("pt-BR");
   using(var dialog=new StyledDialogForm {Text="Pagamento dividido (2 ou 3 formas)",Width=620,Height=445,
    StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,AutoScroll=true}){
    var countLabel=new Label{Left=18,Top=17,Width=175,Height=28,Text="Quantidade de formas:"};
    var two=new RadioButton{Name="amzgSplitTwo",Text="2 formas",Appearance=Appearance.Button,Left=202,Top=10,Width=115,Height=34,TextAlign=ContentAlignment.MiddleCenter,Checked=true};
    var three=new RadioButton{Name="amzgSplitThree",Text="3 formas",Appearance=Appearance.Button,Left=325,Top=10,Width=115,Height=34,TextAlign=ContentAlignment.MiddleCenter};
    var info=new Label{Left=18,Top=52,Width=490,Height=28,Text="Total da venda: "+amount.ToString("C2",br),Font=new Font("Segoe UI",11,FontStyle.Bold)};
    dialog.Controls.AddRange(new Control[]{countLabel,two,three,info});
    var combos=new ComboBox[3];var values=new TextBox[3];var labels=new Label[3];
    for(int i=0;i<3;i++){
     labels[i]=new Label{Name="amzgSplitLabel"+(i+1),Left=18,Top=100+i*57,Width=80,Height=26,Text=(i+1)+"ª forma"};
     combos[i]=new ComboBox{Name="amzgSplitMethod"+(i+1),Left=104,Top=96+i*57,Width=190,DropDownStyle=ComboBoxStyle.DropDownList};
     combos[i].Items.AddRange(methods);combos[i].SelectedIndex=i==0?0:-1;
     values[i]=new TextBox{Name="amzgSplitValue"+(i+1),Left=310,Top=96+i*57,Width=195,TextAlign=HorizontalAlignment.Right,MaxLength=18};
     dialog.Controls.AddRange(new Control[]{labels[i],combos[i],values[i]});
     int index=i;
     values[i].Enter+=(sender,args)=>{if(!values[index].ReadOnly)values[index].SelectAll();};
    }
    var status=new Label{Name="amzgSplitStatus",Left=18,Top=275,Width=540,Height=31};
    var confirm=new Button{Name="amzgSplitConfirm",Text="Confirmar pagamentos",Left=268,Top=308,Width=218,Height=42};
    bool updating=false,secondManual=false;
    decimal[] parts=new decimal[3];
    Action recalculate=()=>{
     if(updating)return;
     updating=true;
     try{
      int n=three.Checked?3:2;
      two.BackColor=n==2?Color.FromArgb(22,75,160):Color.FromArgb(231,240,252);
      two.ForeColor=n==2?Color.White:Color.FromArgb(22,75,160);
      three.BackColor=n==3?Color.FromArgb(22,75,160):Color.FromArgb(231,240,252);
      three.ForeColor=n==3?Color.White:Color.FromArgb(22,75,160);
      for(int i=0;i<3;i++){
       bool visible=i<n;
       labels[i].Visible=visible;combos[i].Visible=visible;values[i].Visible=visible;
       combos[i].Enabled=visible;values[i].Enabled=visible;
       values[i].ReadOnly=!visible||i==n-1;
       values[i].TabStop=visible&&i<n-1;
      }
      decimal first,second=0m;
      bool valid=TrySplitAmount(values[0].Text,out first);
      parts[0]=valid?first:0m;
      decimal afterFirst=Math.Max(0m,amount-parts[0]);
      if(n==2||!secondManual)values[1].Text=afterFirst.ToString("N2",br);
      if(n==3){
       bool secondValid=TrySplitAmount(values[1].Text,out second);
       valid=valid&&secondValid;
       parts[1]=secondValid?second:0m;
       parts[2]=Math.Max(0m,amount-parts[0]-parts[1]);
       values[2].Text=parts[2].ToString("N2",br);
      }else{
       parts[1]=afterFirst;parts[2]=0m;values[2].Text="";
      }
      decimal manual=parts[0]+(n==3?parts[1]:0m);
      bool exceeded=manual>amount;
      decimal unpaid=Math.Max(0m,amount-manual);
      status.Text=!valid?"Informe valores válidos com até duas casas decimais.":exceeded?"Valores informados ultrapassam o total da venda.":"Restante automático na "+n+"ª forma: "+unpaid.ToString("C2",br);
      status.ForeColor=!valid||exceeded?Color.DarkRed:Color.FromArgb(22,75,160);
      confirm.Enabled=valid&&!exceeded&&parts.Take(n).All(x=>x>0m)&&parts.Take(n).Sum()==amount;
     }finally{updating=false;}
    };
    two.CheckedChanged+=(sender,args)=>{if(two.Checked){secondManual=false;recalculate();}};
    three.CheckedChanged+=(sender,args)=>{if(three.Checked){secondManual=false;recalculate();}};
    values[0].TextChanged+=(sender,args)=>recalculate();
    values[1].TextChanged+=(sender,args)=>{if(!updating&&three.Checked){secondManual=true;recalculate();}};
    for(int i=0;i<2;i++){
     int index=i;
     values[i].Leave+=(sender,args)=>{
      if(values[index].ReadOnly||string.IsNullOrWhiteSpace(values[index].Text))return;
      decimal value;if(TrySplitAmount(values[index].Text,out value)){
       updating=true;try{values[index].Text=value.ToString("N2",br);}finally{updating=false;}recalculate();
      }
     };
    }
    dialog.Shown+=(sender,args)=>{recalculate();dialog.PerformLayout();values[0].Focus();};
    recalculate();
    List<KeyValuePair<string,decimal>> selected=null;
    confirm.Click+=(sender,args)=>{
     recalculate();
     if(!confirm.Enabled)return;
     int n=three.Checked?3:2;
     var result=new List<KeyValuePair<string,decimal>>();
     for(int i=0;i<n;i++){
      if(combos[i].SelectedIndex<0){MessageBox.Show("Escolha a "+(i+1)+"ª forma de pagamento.");return;}
      string method=Convert.ToString(combos[i].SelectedItem);
      if(result.Any(p=>p.Key==method)){MessageBox.Show("Utilize cada forma de pagamento apenas uma vez.");return;}
      result.Add(new KeyValuePair<string,decimal>(method,parts[i]));
     }
     if(result.Sum(p=>p.Value)!=amount){MessageBox.Show("A soma dos pagamentos deve ser exatamente "+amount.ToString("C2",br));return;}
     selected=result;dialog.DialogResult=DialogResult.OK;
    };
    dialog.Controls.Add(status);dialog.Controls.Add(confirm);
    return dialog.ShowDialog(this)==DialogResult.OK?selected:null;
   }
  }

  // Gera PDF local simples, sem serviços externos e sem identificar o recibo como NFC-e.
  static string ReceiptAscii(string value){
   string normalized=(value??"").Normalize(NormalizationForm.FormD);
   var result=new StringBuilder();
   foreach(char ch in normalized){
    if(CharUnicodeInfo.GetUnicodeCategory(ch)==UnicodeCategory.NonSpacingMark)continue;
    result.Append(ch>=32&&ch<=126?ch:' ');
   }
   return result.ToString();
  }
  static string PdfHex(string value){
   byte[] data=Encoding.ASCII.GetBytes(ReceiptAscii(value));
   return "<"+BitConverter.ToString(data).Replace("-","")+">";
  }
  string CreateSaleReceiptPdf(long saleId){return CreateSaleReceiptPdfForDatabase(db,saleId);}
  internal static string CreateSaleReceiptPdfForDatabase(string database,long saleId){
   string clientName="",paymentMethod="";
   var lines=new List<string>();
   lines.Add("ARMAZEM GRATIDAO");
   lines.Add("COMPROVANTE DE VENDA - NAO FISCAL");
   lines.Add("Este documento nao substitui nota fiscal ou NFC-e.");
   lines.Add(new string('-',70));
   using(var conn=new SQLiteConnection(new SQLiteConnectionStringBuilder{DataSource=database,ReadOnly=true,FailIfMissing=true}.ToString())){
    conn.Open();
    using(var cmd=new SQLiteCommand("SELECT id,created_at,customer_name,payment_method,gross_total FROM sales WHERE id=@id",conn)){
     cmd.Parameters.AddWithValue("@id",saleId);
     using(var rd=cmd.ExecuteReader()){
      if(!rd.Read())throw new Exception("Venda nao encontrada para gerar comprovante.");
      lines.Add("Venda: "+Convert.ToString(rd["id"])+"   Data: "+Convert.ToString(rd["created_at"]));
      clientName=Convert.ToString(rd["customer_name"]);paymentMethod=Convert.ToString(rd["payment_method"]);
      lines.Add("Cliente: "+clientName);
      lines.Add("Pagamento: "+Convert.ToString(rd["payment_method"]));
      lines.Add("TOTAL: R$ "+Dec(rd["gross_total"]).ToString("N2"));
     }
    }
    lines.Add(new string('-',70));
    lines.Add("PRODUTO                                 QTD      UNIT.       TOTAL");
    using(var cmd=new SQLiteCommand("SELECT name,quantity,unit_price,total FROM sale_items WHERE sale_id=@id ORDER BY id",conn)){
     cmd.Parameters.AddWithValue("@id",saleId);
     using(var rd=cmd.ExecuteReader())while(rd.Read()){
      string name=ReceiptAscii(Convert.ToString(rd["name"]));
      if(name.Length>39)name=name.Substring(0,39);
      lines.Add(name.PadRight(40)+Dec(rd["quantity"]).ToString("0.###").PadLeft(7)+" "+Dec(rd["unit_price"]).ToString("N2").PadLeft(10)+" "+Dec(rd["total"]).ToString("N2").PadLeft(10));
      decimal itemDiscount=Math.Round(Dec(rd["quantity"])*Dec(rd["unit_price"]),2,MidpointRounding.AwayFromZero)-Dec(rd["total"]);if(itemDiscount>0)lines.Add("  Desconto do item: R$ "+itemDiscount.ToString("N2"));
     }
    }
   }
   lines.Add(new string('-',70));
   lines.Add("Obrigado pela preferencia!");
   lines.Add("Documento de controle interno - nao fiscal.");
   string safe=string.Join("_",clientName.Split(Path.GetInvalidFileNameChars(),StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.');
   if(safe.Length>70)safe=safe.Substring(0,70);
   string filename="Venda-"+saleId+(paymentMethod.IndexOf("FIADO",StringComparison.OrdinalIgnoreCase)>=0?"-"+safe:"")+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".pdf";
   return WriteComprovantePdf(lines,filename);
  }
  // Pasta Documentos pode estar sem permissao no Windows 8. Em caso de
  // acesso negado, salvar na pasta de dados do ERP, que ja e usada pelo SQLite.
  // Preserva o local antigo quando ele funciona; nao altera ACLs do Windows.
  static string SaveComprovanteFile(string filename,byte[] content){
   string documents=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    "Armazem Gratidao","Comprovantes");
   string fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "ArmazemGratidaoNovo","Comprovantes");
   try{
    Directory.CreateDirectory(documents);
    string file=Path.Combine(documents,filename);
    File.WriteAllBytes(file,content);
    return file;
   }catch(UnauthorizedAccessException){
    // Pasta Documentos bloqueada: usar a pasta privada do programa.
   }catch(IOException){
    // Pasta indisponivel: tentar salvar no local alternativo.
   }
   Directory.CreateDirectory(fallback);
   string recovered=Path.Combine(fallback,filename);
   File.WriteAllBytes(recovered,content);
   return recovered;
  }

  static string WriteComprovantePdf(List<string> lines,string filename){
   // PDF escrito em objetos padrao; cada pagina suporta 55 linhas.
   var objects=new List<string>();
   objects.Add(""); // catalogo
   objects.Add(""); // paginas
   objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>");
   var pageIds=new List<int>();
   for(int offset=0;offset<lines.Count;offset+=55){
    var pageLines=lines.Skip(offset).Take(55).ToList();
    var content=new StringBuilder();
    // Ícone de cestinho desenhado no PDF (somente ilustrativo; exclusões são feitas no PDV).
    if(offset==0&&filename.StartsWith("Venda-",StringComparison.OrdinalIgnoreCase)){
     content.Append("q 0.12 0.30 0.62 RG 1.6 w ");
     content.Append("510 791 m 548 791 l 544 773 l 514 773 l h S ");
     content.Append("518 797 m 525 806 l 533 806 l 540 797 l S ");
     content.Append("521 785 m 521 777 l 531 785 m 531 777 l 541 785 m 541 777 l S Q\n");
    }
    int y=810;
    foreach(string line in pageLines){
     content.Append("BT /F1 9 Tf 36 ").Append(y).Append(" Td ").Append(PdfHex(line)).Append(" Tj ET\n");
     y-=14;
    }
    int streamLen=Encoding.ASCII.GetByteCount(content.ToString());
    int streamId=objects.Count+1;
    objects.Add("<< /Length "+streamLen+" >>\nstream\n"+content+"endstream");
    int pageId=objects.Count+1;
    objects.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents "+streamId+" 0 R >>");
    pageIds.Add(pageId);
   }
   objects[0]="<< /Type /Catalog /Pages 2 0 R >>";
   objects[1]="<< /Type /Pages /Count "+pageIds.Count+" /Kids [ "+string.Join(" ",pageIds.Select(id=>id+" 0 R"))+" ] >>";
   var pdf=new StringBuilder("%PDF-1.4\n");
   var positions=new List<int>{0};
   foreach(string obj in objects){
    positions.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
    int id=positions.Count-1;
    pdf.Append(id).Append(" 0 obj\n").Append(obj).Append("\nendobj\n");
   }
   int xref=Encoding.ASCII.GetByteCount(pdf.ToString());
   pdf.Append("xref\n0 ").Append(objects.Count+1).Append("\n0000000000 65535 f \n");
   for(int i=1;i<positions.Count;i++)pdf.Append(positions[i].ToString("D10")).Append(" 00000 n \n");
   pdf.Append("trailer\n<< /Size ").Append(objects.Count+1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF");
   return SaveComprovanteFile(filename,Encoding.ASCII.GetBytes(pdf.ToString()));
  }
  string CreateOpenBalancePdf(string clientName){
   var lines=new List<string>{"ARMAZEM GRATIDAO","EXTRATO DE VALORES EM ABERTO - NAO FISCAL","Cliente: "+clientName,"Emitido em: "+DateTime.Now.ToString("dd/MM/yyyy HH:mm"),new string('-',65)};
   decimal sum=0;int count=0;
   using(var conn=Open())using(var cmd=new SQLiteCommand("SELECT s.id,s.created_at,s.gross_total,COALESCE((SELECT SUM(p.amount) FROM credit_payments p WHERE p.sale_id=s.id),0) AS paid FROM sales s WHERE LOWER(TRIM(COALESCE(s.customer_name,'')))=LOWER(TRIM(@client)) AND (UPPER(COALESCE(s.payment_method,'')) LIKE '%FIADO%' OR UPPER(COALESCE(s.status,'')) LIKE '%FIADO%') ORDER BY s.created_at,s.id",conn)){
    cmd.Parameters.AddWithValue("@client",clientName);
    using(var rd=cmd.ExecuteReader())while(rd.Read()){
     decimal due=Dec(rd["gross_total"])-Dec(rd["paid"]);
     if(due<=0)continue;
     count++;sum+=due;
     lines.Add("Venda #"+rd["id"]+"   "+rd["created_at"]+"   Em aberto: R$ "+due.ToString("N2"));
    }
   }
   if(count==0)lines.Add("Nenhuma venda fiado em aberto encontrada.");
   decimal receiptsOnTotal;
   using(var account=Open())receiptsOnTotal=FiadoAccountLedger.Received(account,null,clientName);
   lines.Add(new string('-',65));
   lines.Add("SUBTOTAL DAS VENDAS: R$ "+sum.ToString("N2"));
   lines.Add("RECEBIMENTOS NO SALDO TOTAL: R$ "+receiptsOnTotal.ToString("N2"));
   lines.Add("TOTAL EM ABERTO: R$ "+Math.Max(0m,sum-receiptsOnTotal).ToString("N2"));
   lines.Add("Extrato informativo. Nao substitui nota fiscal.");
   return WriteComprovantePdf(lines,"Fiado-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".pdf");
  }
  string CreateReceiptText(long saleId){
   var lines=new List<string>{"ARMAZEM GRATIDAO","CUPOM DE VENDA - NAO FISCAL",new string('-',38)};
   using(var conn=Open()){
    using(var cmd=new SQLiteCommand("SELECT created_at,customer_name,payment_method,gross_total FROM sales WHERE id=@id",conn)){
     cmd.Parameters.AddWithValue("@id",saleId);
     using(var rd=cmd.ExecuteReader()){
      if(!rd.Read())throw new Exception("Venda não encontrada.");
      lines.Add("Venda #"+saleId+"   "+rd["created_at"]);
      lines.Add("Cliente: "+rd["customer_name"]);lines.Add("Pagamento: "+rd["payment_method"]);
      lines.Add("TOTAL R$ "+Dec(rd["gross_total"]).ToString("N2"));
     }
    }
    using(var cmd=new SQLiteCommand("SELECT name,quantity,unit_price,total FROM sale_items WHERE sale_id=@id ORDER BY id",conn)){
     cmd.Parameters.AddWithValue("@id",saleId);
     using(var rd=cmd.ExecuteReader())while(rd.Read()){
      lines.Add(Convert.ToString(rd["name"]));
      lines.Add(Dec(rd["quantity"]).ToString("0.###")+" x R$ "+Dec(rd["unit_price"]).ToString("N2")+" = R$ "+Dec(rd["total"]).ToString("N2"));
      decimal itemDiscount=Math.Round(Dec(rd["quantity"])*Dec(rd["unit_price"]),2,MidpointRounding.AwayFromZero)-Dec(rd["total"]);if(itemDiscount>0)lines.Add("Desconto do item: R$ "+itemDiscount.ToString("N2"));
     }
    }
   }
   lines.Add(new string('-',38));lines.Add("Comprovante nao fiscal.");
   return SaveComprovanteFile("Cupom-Venda-"+saleId+".txt",Encoding.UTF8.GetBytes(string.Join(Environment.NewLine,lines.ToArray())+Environment.NewLine));
  }
  void OfferSaleReceipt(long saleId,string clientName,decimal saleTotal){
   try{
    using(var dialog=new StyledDialogForm{Text="Comprovantes e WhatsApp - Venda #"+saleId,Width=660,Height=330,StartPosition=FormStartPosition.CenterParent,BackColor=Color.FromArgb(229,242,255)}){
     var title=new Label{Text="Escolha o documento para o cliente:",Left=16,Top=18,Width=610,Height=30,Font=new Font("Segoe UI",12,FontStyle.Bold)};
     var option=new ComboBox{Left=16,Top=58,Width=600,DropDownStyle=ComboBoxStyle.DropDownList};
     option.Items.AddRange(new object[]{"Cupom de venda (TXT - não fiscal)","Comprovante da venda (PDF - não fiscal)","Total em aberto do cliente (PDF - não fiscal)"});
     option.SelectedIndex=0;
     var send=new Button{Text="Preparar envio WhatsApp",Left=16,Top=120,Width=230,Height=43};
     var save=new Button{Text="Gerar e abrir arquivo",Left=258,Top=120,Width=210,Height=43};
     var close=new Button{Text="Fechar",Left=480,Top=120,Width=135,Height=43};
     var note=new Label{Text="O arquivo fica em Documentos / Armazem Gratidao / Comprovantes.\nSe o acesso for negado, será salvo em AppData / Local / ArmazemGratidaoNovo / Comprovantes.\nNo WhatsApp, selecione o anexo manualmente.\nCupom não fiscal não substitui NFC-e autorizada.",Left=16,Top=182,Width=610,Height=104};
     Func<string> generate=()=>{
      if(option.SelectedIndex==0)return CreateReceiptText(saleId);
      if(option.SelectedIndex==1)return CreateSaleReceiptPdf(saleId);
      if(string.IsNullOrWhiteSpace(clientName)||string.Equals(clientName,"Consumidor",StringComparison.OrdinalIgnoreCase))throw new Exception("Selecione um cliente identificado para consultar o saldo em aberto.");
      return CreateOpenBalancePdf(clientName);
     };
     save.Click+=(sender,args)=>{try{string file=generate();Process.Start(new ProcessStartInfo(file){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(ex.Message,"Comprovante");}};
     send.Click+=(sender,args)=>{
      try{
       string file=generate();
       string label=option.SelectedIndex==2?"extrato de valores em aberto":"comprovante da venda #"+saleId;
       string url="https://wa.me/?text="+Uri.EscapeDataString("Armazém Gratidão: segue "+label+".");
       Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
       MessageBox.Show("Documento salvo:\n"+file+"\n\nSelecione o contato e anexe este arquivo na conversa do WhatsApp. O envio não é automático.","WhatsApp");
      }catch(Exception ex){MessageBox.Show(ex.Message,"WhatsApp");}
     };
     close.Click+=(sender,args)=>dialog.Close();
     dialog.Controls.AddRange(new Control[]{title,option,send,save,close,note});dialog.ShowDialog(this);
    }
   }catch(Exception ex){MessageBox.Show("Venda salva, mas erro no comprovante: "+ex.Message,"Comprovante");}
  }
  // Alerta de possível repetição; não bloqueia vendas legítimas do mesmo dia.
  bool ConfirmManualSaleDate(){
   if(!manualEntry)return true;
   using(var dialog=new StyledDialogForm{Text="Conferir data da venda anotada",Width=500,Height=250,MinimumSize=new Size(460,220),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.White}){
    var title=new Label{Text="Produtos lançados. Confira a data e hora ORIGINAL desta venda:",Left=18,Top=17,Width=450,Height=42,Font=new Font("Segoe UI",10,FontStyle.Bold)};
    var picker=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="dd/MM/yyyy HH:mm:ss",ShowUpDown=true,Left=18,Top=70,Width=255,Value=manualDate.Value};
    var ok=new Button{Text="Confirmar data e continuar",Left=18,Top=128,Width=240,Height=38,BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White,DialogResult=DialogResult.OK};
    var cancel=new Button{Text="Voltar aos produtos",Left=272,Top=128,Width=175,Height=38,DialogResult=DialogResult.Cancel};
    dialog.Controls.AddRange(new Control[]{title,picker,ok,cancel});dialog.AcceptButton=ok;dialog.CancelButton=cancel;
    if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
    if(picker.Value>DateTime.Now.AddMinutes(2)){MessageBox.Show("A data da venda anotada não pode estar no futuro.");return false;}
    manualDate.Value=picker.Value;return true;
   }
  }
  // Dialogo de pagamento com layout proprio: nenhuma barra global pode sobrepor a grade.
  static void RoundPaymentControl(Control control,int radius){
   Action fit=()=>{
    int w=control.Width-1,h=control.Height-1,d=radius*2;
    if(w<d+2||h<d+2)return;
    using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
     path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);
     path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();
     var old=control.Region;control.Region=new Region(path);if(old!=null)old.Dispose();
    }
   };
   control.Resize+=(s,e)=>fit();fit();
  }
  // Identificadores antigos continuam validos no historico e nas taxas cadastradas.
  static readonly string[] paymentLeft={"DINHEIRO","PIX","PIX_QR","PIX_SEM_QR"};
  static readonly string[] paymentMiddle={"DEBITO","CREDITO","ALELO","PLUXXE"};
  static readonly string[] paymentRight={"TICKET","VR","FIADO","DIVIDIDO"};
  bool ShowPaymentChoice(){
   var blue=Color.FromArgb(7,43,98);
   var red=Color.FromArgb(190,0,0);
   var background=Color.FromArgb(234,237,242);
   var work=Screen.FromControl(this).WorkingArea;
   using(var dialog=new Form{Name="amzgPaymentChoice",Text="Armazém Gratidão - PDV",
    StartPosition=FormStartPosition.CenterParent,BackColor=background,
    ForeColor=blue,AutoScaleMode=AutoScaleMode.None,
    Font=new Font("Segoe UI",10,FontStyle.Bold),
    Size=new Size(Math.Min(790,work.Width-24),Math.Min(470,work.Height-24)),
    MinimumSize=new Size(Math.Min(680,work.Width-24),Math.Min(390,work.Height-24))}){
    bool compact=dialog.Width<740||dialog.Height<440;
    float buttonFont=compact?9f:10f;
    Func<string,string,Color,Button> makeButton=(name,text,color)=>{
     var b=new Button{Name=name,Text=text,Dock=DockStyle.Fill,Margin=new Padding(4,3,4,3),
      Font=new Font("Segoe UI",buttonFont,FontStyle.Bold),BackColor=color,ForeColor=Color.White,
      UseVisualStyleBackColor=false,FlatStyle=FlatStyle.Flat,UseMnemonic=false};
     b.FlatAppearance.BorderSize=0;
     b.FlatAppearance.MouseOverBackColor=Color.FromArgb(35,80,140);
     b.FlatAppearance.MouseDownBackColor=Color.FromArgb(15,50,100);
     RoundPaymentControl(b,8);return b;
    };
    var root=new TableLayoutPanel{Name="amzgPaymentRoot",Dock=DockStyle.Fill,
     ColumnCount=1,RowCount=5,Padding=new Padding(10),Margin=new Padding(0),BackColor=background};
    root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute,compact?32:42));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute,compact?36:48));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute,compact?34:42));
    root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute,compact?36:44));
    var header=new Label{Text="Escolha a forma de pagamento",Dock=DockStyle.Fill,
     Margin=new Padding(4,0,4,3),BackColor=blue,ForeColor=Color.White,
     TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",compact?15:20,FontStyle.Bold)};
    RoundPaymentControl(header,9);root.Controls.Add(header,0,0);
    var title=new Label{Name="amzgPaymentTotal",Dock=DockStyle.Fill,Margin=new Padding(0),
     TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",compact?18:24,FontStyle.Bold),ForeColor=red};
    root.Controls.Add(title,0,1);
    var discountBar=new TableLayoutPanel{Name="amzgPaymentDiscountBar",Dock=DockStyle.Fill,
     ColumnCount=5,RowCount=1,Margin=new Padding(4,2,4,3),CellBorderStyle=TableLayoutPanelCellBorderStyle.None};
    foreach(float percent in new float[]{27,16,19,17,21})discountBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,percent));
    discountBar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    var discountButton=new Button{Name="amzgPaymentDiscount",Text="Conceder desconto:",Dock=DockStyle.Fill,
     Margin=new Padding(0),FlatStyle=FlatStyle.Flat,BackColor=background,ForeColor=blue,
     UseVisualStyleBackColor=false,Font=new Font("Segoe UI",compact?9:11,FontStyle.Bold)};
    discountButton.FlatAppearance.BorderSize=0;
    var reais=new RadioButton{Name="amzgPaymentDiscountAmount",Text="R$ (valor)",Dock=DockStyle.Fill,
     Margin=new Padding(0),Checked=!discountPercent,Font=new Font("Segoe UI",9,FontStyle.Regular)};
    var percentMode=new RadioButton{Name="amzgPaymentDiscountPercent",Text="% (percentual)",Dock=DockStyle.Fill,
     Margin=new Padding(0),Checked=discountPercent,Font=new Font("Segoe UI",9,FontStyle.Regular)};
    var value=new NumericUpDown{Name="amzgPaymentDiscountValue",DecimalPlaces=2,Minimum=0,
     Maximum=discountPercent?100m:99999999m,Value=Math.Min(discountPercent?100m:99999999m,discountValue),
     Dock=DockStyle.Fill,Margin=new Padding(3,7,3,0),TextAlign=HorizontalAlignment.Right,
     Font=new Font("Segoe UI",11,FontStyle.Bold),BackColor=Color.White};
    var calculator=makeButton("amzgOpenCalculatorModule","▦ Calculadora",blue);
    calculator.Click+=(s,e)=>CalculatorShortcut.Open();
    discountBar.Controls.Add(discountButton,0,0);discountBar.Controls.Add(reais,1,0);
    discountBar.Controls.Add(percentMode,2,0);discountBar.Controls.Add(value,3,0);
    discountBar.Controls.Add(calculator,4,0);root.Controls.Add(discountBar,0,2);
    decimal gross=cart.Sum(i=>i.Total);
    Func<decimal> proposed=()=>percentMode.Checked?Math.Round(gross*value.Value/100m,2,MidpointRounding.AwayFromZero):value.Value;
    Action refresh=()=>title.Text="TOTAL DA VENDA: R$ "+Math.Max(0,gross-proposed()).ToString("N2",CultureInfo.GetCultureInfo("pt-BR"));
    percentMode.CheckedChanged+=(s,e)=>{value.Maximum=percentMode.Checked?100m:99999999m;refresh();};
    value.ValueChanged+=(s,e)=>refresh();
    // Mantem a janela de motivo do desconto acessivel pelo titulo da faixa.
    discountButton.Click+=(s,e)=>{
     ConfigureDiscount();percentMode.Checked=discountPercent;reais.Checked=!discountPercent;
     value.Maximum=discountPercent?100m:99999999m;value.Value=Math.Min(value.Maximum,discountValue);refresh();
    };
    refresh();
    var labels=new Dictionary<string,string>{
     {"PIX_QR","PIX QR"},{"PIX_SEM_QR","PIX SEM QR"},{"DEBITO","DÉBITO"},{"CREDITO","CRÉDITO"},
     {"PLUXXE","PLUXEE"},{"DIVIDIDO","DIVIDIDO (até 3 formas)"}
    };
    var columns=new[]{paymentLeft,paymentMiddle,paymentRight};
    int rows=columns.Max(x=>x.Length);
    var choices=new TableLayoutPanel{Name="amzgPaymentGrid",Dock=DockStyle.Fill,ColumnCount=columns.Length,RowCount=rows,
     AutoScroll=false,Margin=new Padding(0,3,0,3),GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
    for(int col=0;col<columns.Length;col++)choices.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns.Length));
    for(int row=0;row<rows;row++)choices.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
    for(int column=0;column<columns.Length;column++){
     var methods=columns[column];
     for(int row=0;row<methods.Length;row++){
      string selected=methods[row],caption;
      if(!payment.Items.Contains(selected))continue;
      if(!labels.TryGetValue(selected,out caption))caption=selected.Replace('_',' ');
     var btn=makeButton("amzgPay_"+selected,caption,blue);
     btn.Click+=(sender,args)=>{
      // Preserva os identificadores usados pelo caixa, taxas, Pix e fiado.
      if(gross>0&&proposed()>=gross){MessageBox.Show(dialog,"O desconto deve ser menor que o total da venda.");value.Focus();return;}
      if(discountValue!=value.Value||discountPercent!=percentMode.Checked){
       discountMode.SelectedIndex=percentMode.Checked?1:0;discountInput.Value=value.Value;
       discountPercent=percentMode.Checked;discountValue=value.Value;
       discountReason=value.Value==0?"":(string.IsNullOrWhiteSpace(discountReason)?"Pagamento à vista":discountReason);Render();
      }
      payment.SelectedItem=selected;dialog.DialogResult=DialogResult.OK;dialog.Close();
     };
      choices.Controls.Add(btn,column,row);
     }
    }
    root.Controls.Add(choices,0,3);
    var footer=new TableLayoutPanel{Name="amzgPaymentFooter",Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,
     Margin=new Padding(4,3,4,0),Padding=new Padding(0,4,0,0)};
    footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
    footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
    footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
    footer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    var cancel=makeButton("amzgPaymentBack","← Voltar à venda",red);
    cancel.DialogResult=DialogResult.Cancel;
    footer.Controls.Add(cancel,1,0);root.Controls.Add(footer,0,4);
    dialog.Controls.Add(root);dialog.CancelButton=cancel;
    return dialog.ShowDialog(this)==DialogResult.OK;
   }
  }
  // Controle de casco APENAS para Coca retornavel de 1 litro vidro ou de 2 litros.
  internal static bool IsCocaReturnableBottle(string description){
   if(string.IsNullOrWhiteSpace(description))return false;
   string normalized=description.Normalize(NormalizationForm.FormD);
   var clean=new StringBuilder(normalized.Length);
   foreach(char character in normalized)
    if(CharUnicodeInfo.GetUnicodeCategory(character)!=UnicodeCategory.NonSpacingMark)
     clean.Append(char.ToLowerInvariant(character));
   string name=System.Text.RegularExpressions.Regex.Replace(clean.ToString(),@"[^a-z0-9]+"," ").Trim();
   if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"(?:^| )coca(?: |$)"))return false;
   bool liter1=System.Text.RegularExpressions.Regex.IsMatch(name,@"(?:^| )(?:1\s*(?:l|litro|litros)|1000\s*ml)(?: |$)");
   bool liter2=System.Text.RegularExpressions.Regex.IsMatch(name,@"(?:^| )(?:2\s*(?:l|litro|litros)|2000\s*ml)(?: |$)");
   if(!liter1&&!liter2)return false;
   if(System.Text.RegularExpressions.Regex.IsMatch(name,@"\b(?:nao|sem)\s+retorn\w*\b"))return false;
   bool returnable=System.Text.RegularExpressions.Regex.IsMatch(name,@"\b(?:retorn\w*|ret|casco)\b");
   bool glass1=liter1&&System.Text.RegularExpressions.Regex.IsMatch(name,@"\bvidro\b");
   return returnable||glass1;
  }
  bool SelectBottleLoan(out int count,out bool paid){
   count=0;paid=false;
   var eligible=cart.Where(i=>IsCocaReturnableBottle(i.Name)).ToList();
   if(eligible.Count==0)return true;
   using(var dialog=new StyledDialogForm{Text="Cascos retornáveis — controle separado",Width=520,Height=285,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(229,242,255)}){
    var title=new Label{Text="O cliente levou casco retornável junto com a bebida?",Left=18,Top=16,Width=475,Height=35,Font=new Font("Segoe UI",11,FontStyle.Bold)};
    var qtyLabel=new Label{Text="Quantidade de cascos:",Left=18,Top=64,Width=195,Height=28};
    decimal suggested=Math.Max(1m,Math.Min(999m,Math.Ceiling(eligible.Sum(i=>i.Qty))));
    var qty=new NumericUpDown{Minimum=1,Maximum=999,Value=suggested,Left=215,Top=61,Width=90};
    var deposit=new CheckBox{Text="Recebeu a caução de R$ 4 por casco",Left=18,Top=108,Width=445,Height=30,Checked=true};
    var note=new Label{Text="A caução não entra no valor da venda. O nome e a retirada entram no controle de cascos.",Left=18,Top=145,Width=475,Height=36};
    var yes=new Button{Text="Registrar casco",Left=18,Top=195,Width=150,Height=35,DialogResult=DialogResult.OK};
    var no=new Button{Text="Sem casco",Left=178,Top=195,Width=130,Height=35,DialogResult=DialogResult.Ignore};
    var back=new Button{Text="Voltar",Left=318,Top=195,Width=100,Height=35,DialogResult=DialogResult.Cancel};
    dialog.Controls.AddRange(new Control[]{title,qtyLabel,qty,deposit,note,yes,no,back});
    var result=dialog.ShowDialog(this);
    if(result==DialogResult.Cancel)return false;
    if(result==DialogResult.OK){count=(int)qty.Value;paid=deposit.Checked;}
    return true;
   }
  }
  bool ConfirmCashReceived(decimal totalDue){
   using(var dialog=new StyledDialogForm{
    Text=manualEntry?"Lançamento rápido | Dinheiro recebido":"PDV | Pagamento em dinheiro",Width=530,Height=355,
    MinimumSize=new Size(490,325),StartPosition=FormStartPosition.CenterParent,
    FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
    BackColor=Color.FromArgb(229,242,255),KeyPreview=true
   }){
    var totalLabel=new Label{Text=(manualEntry?"VENDA ANOTADA | TOTAL: R$ ":"TOTAL DA VENDA: R$ ")+totalDue.ToString("N2"),Left=20,Top=16,Width=475,Height=52,
     Font=new Font("Segoe UI",17,FontStyle.Bold),ForeColor=Color.FromArgb(22,75,160)};
    var inputLabel=new Label{Text="Valor recebido em dinheiro (R$):",Left=20,Top=86,Width=460,Height=26,
     Font=new Font("Segoe UI",10,FontStyle.Bold)};
    var cash=new CashEntry{Name="amzgCashReceived",Left=20,Top=116,Width=462,Height=42,
     Font=new Font("Segoe UI",18,FontStyle.Bold)};
    // Sugestao do total somente se nenhum valor tiver sido informado antes.
    cash.Value=manualEntry&&received.Value>0m?received.Value:totalDue;
    var change=new Label{Name="amzgCashChange",Left=20,Top=167,Width=465,Height=44,Font=new Font("Segoe UI",14,FontStyle.Bold)};
    var confirm=new Button{Name="amzgCashConfirm",Text="Confirmar dinheiro",Left=20,Top=239,Width=230,Height=42,
     BackColor=Color.FromArgb(22,75,160),ForeColor=Color.White};
    var cancel=new Button{Text="Voltar à venda",Left=265,Top=239,Width=216,Height=42,DialogResult=DialogResult.Cancel};
    Action calculate=()=>{
     decimal value;
     bool valid=cash.TryValue(out value)&&!string.IsNullOrWhiteSpace(cash.Text);
     if(!valid){change.Text=string.IsNullOrWhiteSpace(cash.Text)?"FALTA: R$ "+totalDue.ToString("N2",CultureInfo.GetCultureInfo("pt-BR")):"Valor recebido inválido";change.ForeColor=Color.DarkRed;}
     else ShowCashDifference(change,value,totalDue);
     confirm.Enabled=valid&&value>=totalDue;
    };
    cash.TextChanged+=(sender,args)=>calculate();
    cash.Leave+=(sender,args)=>cash.FormatValue();
    calculate();
    confirm.Click+=(sender,args)=>{
     decimal value;
     if(!cash.TryValue(out value)||string.IsNullOrWhiteSpace(cash.Text)||value<totalDue){calculate();cash.Focus();return;}
     dialog.DialogResult=DialogResult.OK;dialog.Close();
    };
    dialog.Controls.AddRange(new Control[]{totalLabel,inputLabel,cash,change,confirm,cancel});
    dialog.AcceptButton=confirm;dialog.CancelButton=cancel;
    dialog.Shown+=(sender,args)=>{cash.Focus();cash.Select(0,cash.Text.Length);};
    if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
    // Somente salvar o valor informado após confirmação da janela.
    received.Value=cash.Value;
    UpdateChange();
    return true;
   }
  }
  void Finish(){
   if(finishingSale)return;
   if(cart.Count==0){MessageBox.Show("Carrinho vazio.");return;}
   bool chosen=paymentPreselected;paymentPreselected=false;
   if(!chosen&&!ShowPaymentChoice())return;
   if(DiscountAmount()>=cart.Sum(i=>i.Total)){MessageBox.Show("O desconto deve ser menor que o total da venda.");return;}
   if(!ConfirmManualSaleDate())return;
   foreach(var item in cart){
    if(item.Id<=0||item.Qty<=0||item.Price<0||item.Cost<0||item.Total<=0){
     MessageBox.Show("Item inválido no carrinho: "+item.Name+". Confira quantidade, preço e cadastro antes de finalizar.","Conferência dos itens",MessageBoxButtons.OK,MessageBoxIcon.Warning);
     return;
    }
   }
   // Nova conferência: a quantidade real também pode ser corrigida antes do pagamento.
   // Somar todas as linhas do mesmo produto e nunca permitir estoque negativo.
   try{
    var requirements=cart.GroupBy(x=>x.Id).Select(g=>new {Product=g.First(),Required=g.Sum(x=>x.Qty)}).ToList();
    foreach(var requirement in requirements){
     decimal available;
     using(var connection=Open())
     using(var check=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",connection)){
      check.Parameters.AddWithValue("@id",requirement.Product.Id);
      var value=check.ExecuteScalar();
      if(value==null || value==DBNull.Value)throw new Exception("Produto não encontrado: "+requirement.Product.Name);
      available=Dec(value);
     }
     if(available<requirement.Required){
      if(!AdjustEmptyStock(requirement.Product,available,requirement.Required))return;
      using(var connection=Open())
      using(var check=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",connection)){
       check.Parameters.AddWithValue("@id",requirement.Product.Id);
       available=Dec(check.ExecuteScalar());
      }
      if(available<requirement.Required){MessageBox.Show("Estoque ainda insuficiente para "+requirement.Product.Name);return;}
     }
    }
   }catch(Exception ex){MessageBox.Show("Conferência de estoque não concluída: "+ex.Message,"PDV",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
   var method=Convert.ToString(payment.SelectedItem);
   string customerName=string.IsNullOrWhiteSpace(customer.Text)?"Consumidor":customer.Text.Trim();
   int bottleCount;bool bottlePaid;
   if(!SelectBottleLoan(out bottleCount,out bottlePaid))return;
   if(bottleCount>0 && string.Equals(customerName,"Consumidor",StringComparison.OrdinalIgnoreCase)){
    ChooseCustomerInWindow();customerName=customer.Text.Trim();
    if(customerName.Length<2 || string.Equals(customerName,"Consumidor",StringComparison.OrdinalIgnoreCase)){MessageBox.Show("Selecione um cliente para controlar os cascos.");return;}
   }
   var gross=cart.Sum(i=>i.Total);
   var discount=DiscountAmount();
   var sum=gross-discount;
   if(sum<=0){MessageBox.Show("A venda precisa ter total maior que zero. Confira os preços dos itens.","Valor inválido",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
   List<KeyValuePair<string,decimal>> split=null;
   if(method=="DIVIDIDO"){split=SelectSplitPayments(sum);if(split==null)return;}
   if(method=="DINHEIRO"&&!ConfirmCashReceived(sum))return;
   if(method=="DINHEIRO"&&received.Value<sum){MessageBox.Show("Valor recebido menor que o total.");return;}
   // A selecao do cliente e a ultima etapa do pagamento, inclusive no dividido com Fiado.
   bool requiresFiadoCustomer=method=="FIADO"||(method=="DIVIDIDO"&&split.Any(p=>p.Key=="FIADO"));
   if(requiresFiadoCustomer){
    if(!ChooseCustomerInWindow(true))return;
    customerName=customer.Text.Trim();
    if(!CustomerRegistered(customerName)){
     MessageBox.Show("Selecione ou cadastre um cliente valido para o Fiado.","Cliente obrigatorio");return;
    }
   }
   string details=method=="DIVIDIDO"?string.Join(Environment.NewLine,split.Select(p=>p.Key+": R$ "+p.Value.ToString("N2"))):"Pagamento: "+method;
   if(method=="DINHEIRO")details+=Environment.NewLine+"Recebido: R$ "+received.Value.ToString("N2")+Environment.NewLine+"Troco: R$ "+(received.Value-sum).ToString("N2");
   // A taxa é custo do estabelecimento e nunca aumenta o valor pago pelo cliente.
   Dictionary<string,decimal> feeRates;
   try{using(var read=Open())feeRates=PaymentFees.Load(read);}
   catch(Exception ex){MessageBox.Show("Não foi possível consultar as taxas: "+ex.Message,"Venda não iniciada",MessageBoxButtons.OK,MessageBoxIcon.Error);return;}
   bool splitFiado=method=="DIVIDIDO"&&split.Any(p=>p.Key=="FIADO");
   string recordedMethod=splitFiado?"FIADO":method;
   var paymentParts=method=="FIADO"?new List<KeyValuePair<string,decimal>>():method=="DIVIDIDO"?split.Where(p=>p.Key!="FIADO").ToList():new List<KeyValuePair<string,decimal>>{new KeyValuePair<string,decimal>(method,sum)};
   decimal estimatedFee=paymentParts.Sum(p=>PaymentFees.Fee(feeRates,p.Key,p.Value));
   details+=Environment.NewLine+"Cliente: "+customerName;
   if(bottleCount>0)details+=Environment.NewLine+"Cascos: "+bottleCount+" | Caução "+(bottlePaid?"recebida":"pendente")+" (fora da venda)";
   if(estimatedFee>0)details+=Environment.NewLine+"Taxas da operadora: R$ "+estimatedFee.ToString("N2")+" (custo da loja)";

   if(discount>0)details+=Environment.NewLine+"Subtotal: R$ "+gross.ToString("N2")+" | Desconto: R$ "+discount.ToString("N2")+(string.IsNullOrWhiteSpace(discountReason)?"":" | Motivo: "+discountReason);
   if(manualEntry && manualDate.Value>DateTime.Now.AddMinutes(2)){MessageBox.Show("A data da venda anotada não pode estar no futuro.");return;}
   if(!manualEntry&&retroSaleDate.HasValue){
    try{ResolveSaleDate(DateTime.Now,retroSaleDate,retroSaleExactTime);}catch(Exception ex){MessageBox.Show(ex.Message,"Data da venda");return;}
    details+=Environment.NewLine+"VENDA RETROATIVA: "+retroSaleDate.Value.ToString(retroSaleExactTime?"dd/MM/yyyy HH:mm:ss":"dd/MM/yyyy")+" (estoque baixado normalmente)";
   }
   if(MessageBox.Show("Total: R$ "+sum.ToString("N2")+Environment.NewLine+details+Environment.NewLine+Environment.NewLine+"Confirmar finalização?","Conferir pagamento",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   finishingSale=true;
   try {
    string saleDate=(manualEntry?manualDate.Value:ResolveSaleDate(DateTime.Now,retroSaleDate,retroSaleExactTime)).ToString("yyyy-MM-dd HH:mm:ss");
    if(bottleCount>0)CascosForm.EnsureSaleLink(db);
    // Prepara a carteira antes da transacao; bloqueia a venda se o backup inicial falhar.
    if(method=="FIADO" || splitFiado){FiadoClientesForm.EnsureCustomerCredit(db);FiadoClientesForm.EnsureCreditLimits(db);}
    using(var c=Open()){
     ValidateSaleSchema(c,recordedMethod);
     if(splitFiado)RequireColumns(c,"sale_payments","sale_id","payment_method","amount");
     using(var tx=c.BeginTransaction()) {
     // Autorizar somente a baixa da venda, dentro da mesma transação dos itens e da auditoria.
     // A proteção original do estoque é restaurada antes do COMMIT.
     bool hasStockContext=false;int previousAuthorization=0;string previousOperation="";
     using(var check=new SQLiteCommand("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='runtime_operation_context'",c,tx))
      hasStockContext=Convert.ToInt32(check.ExecuteScalar())>0;
     if(hasStockContext){
      using(var get=new SQLiteCommand("SELECT authorized,operation FROM runtime_operation_context WHERE id=1",c,tx))
      using(var reader=get.ExecuteReader()){
       if(!reader.Read())throw new Exception("Proteção de estoque inconsistente: contexto de autorização ausente. Venda não gravada.");
       previousAuthorization=Convert.ToInt32(reader["authorized"]);
       previousOperation=Convert.ToString(reader["operation"]);
      }
      using(var authorize=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=1,operation='VENDA_PDV_AUDITADA' WHERE id=1",c,tx))
       if(authorize.ExecuteNonQuery()!=1)throw new Exception("Não foi possível autorizar a baixa de estoque da venda.");
     }
     if(method=="FIADO" || splitFiado){
      decimal plannedFiado=method=="FIADO"?sum:split.Where(part=>part.Key=="FIADO").Sum(part=>part.Value);
      // Lancamentos historicos nao consomem o limite do periodo atual.
      if(!manualEntry){
       try{FiadoClientesForm.EnforceCreditLimit(c,tx,customerName,plannedFiado);}
       catch(InvalidOperationException limitError) when (limitError.Message.StartsWith("Limite de Fiado ",StringComparison.Ordinal)){
        if(MessageBox.Show(this,limitError.Message+Environment.NewLine+
          "Autorizar esta venda acima do limite? A autorização será registrada.",
          "Autorizar limite do Fiado",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
          MessageBoxDefaultButton.Button2)!=DialogResult.Yes)throw;
        using(var audit=new SQLiteCommand(
          "CREATE TABLE IF NOT EXISTS fiado_limit_overrides(id INTEGER PRIMARY KEY AUTOINCREMENT,customer_name TEXT NOT NULL,amount NUMERIC NOT NULL,authorized_at TEXT NOT NULL)",c,tx))
          audit.ExecuteNonQuery();
        using(var audit=new SQLiteCommand(
          "INSERT INTO fiado_limit_overrides(customer_name,amount,authorized_at) VALUES(@name,@amount,datetime('now','localtime'))",c,tx)){
          audit.Parameters.AddWithValue("@name",customerName);
          audit.Parameters.AddWithValue("@amount",plannedFiado);
          audit.ExecuteNonQuery();
        }
       }
      }
     }
     long saleId;
     using(var cmd=new SQLiteCommand("INSERT INTO sales(customer_name,payment_method,gross_total,total_cost,net_profit,profit_reserve_10,created_at) VALUES(@customer,@method,@total,@cost,@profit,@reserve,@saleDate); SELECT last_insert_rowid();",c,tx)){
      var cost=cart.Sum(i=>i.Cost*i.Qty);var profit=sum-cost;
      cmd.Parameters.AddWithValue("@saleDate",saleDate);cmd.Parameters.AddWithValue("@customer",customerName);cmd.Parameters.AddWithValue("@method",recordedMethod);cmd.Parameters.AddWithValue("@total",sum);cmd.Parameters.AddWithValue("@cost",cost);cmd.Parameters.AddWithValue("@profit",profit);cmd.Parameters.AddWithValue("@reserve",Math.Round(profit*0.10M,2));cmd.Parameters.AddWithValue("@received",method=="DINHEIRO"?received.Value:sum);cmd.Parameters.AddWithValue("@change",method=="DINHEIRO"?received.Value-sum:0);cmd.Parameters.AddWithValue("@status",method=="FIADO"?"FIADO":"CONCLUIDA");saleId=Convert.ToInt64(cmd.ExecuteScalar());
     }
     if(bottleCount>0)CascosForm.RecordFromSale(c,tx,saleId,customerName,bottleCount,bottlePaid,saleDate);
     // Nao consumir carteira automaticamente ao finalizar nova venda fiada.
     // O cliente decide quando usar o credito em Fiado > Pagar Fiado com credito.
     if(cart.Any(i=>i.LineDiscount>0)){
      using(var q=new SQLiteCommand("CREATE TABLE IF NOT EXISTS sale_item_discounts(sale_item_id INTEGER PRIMARY KEY,sale_id INTEGER NOT NULL,discount_amount NUMERIC NOT NULL,gross_before NUMERIC NOT NULL)",c,tx))q.ExecuteNonQuery();
     }
     if(discount>0){
      using(var create=new SQLiteCommand("CREATE TABLE IF NOT EXISTS sale_discounts(sale_id INTEGER PRIMARY KEY,gross_before NUMERIC NOT NULL,discount_amount NUMERIC NOT NULL,discount_type TEXT NOT NULL,discount_value NUMERIC NOT NULL)",c,tx))create.ExecuteNonQuery();
      using(var ins=new SQLiteCommand("INSERT INTO sale_discounts(sale_id,gross_before,discount_amount,discount_type,discount_value) VALUES(@sale,@gross,@amount,@type,@value)",c,tx)){
       ins.Parameters.AddWithValue("@sale",saleId);ins.Parameters.AddWithValue("@gross",gross);ins.Parameters.AddWithValue("@amount",discount);ins.Parameters.AddWithValue("@type",discountPercent?"PERCENT":"AMOUNT");ins.Parameters.AddWithValue("@value",discountValue);ins.ExecuteNonQuery();
      }
      using(var q=new SQLiteCommand("CREATE TABLE IF NOT EXISTS sale_discount_reasons(sale_id INTEGER PRIMARY KEY,reason TEXT NOT NULL)",c,tx))q.ExecuteNonQuery();
      using(var q=new SQLiteCommand("INSERT INTO sale_discount_reasons(sale_id,reason) VALUES(@id,@reason)",c,tx)){q.Parameters.AddWithValue("@id",saleId);q.Parameters.AddWithValue("@reason",discountReason);q.ExecuteNonQuery();}
     }
     foreach(var i in cart) {
      decimal before;
      using(var q=new SQLiteCommand("SELECT stock FROM products WHERE id=@id",c,tx)){q.Parameters.AddWithValue("@id",i.Id);before=Dec(q.ExecuteScalar());}
      if(before<i.Qty)throw new Exception("Estoque insuficiente: "+i.Name+". Venda cancelada sem alteracoes.");
      using(var q=new SQLiteCommand("UPDATE products SET stock=stock-@qty WHERE id=@id AND stock>=@qty",c,tx)){q.Parameters.AddWithValue("@qty",i.Qty);q.Parameters.AddWithValue("@id",i.Id);if(q.ExecuteNonQuery()!=1)throw new Exception("Falha na baixa de estoque: "+i.Name);}
      using(var q=new SQLiteCommand("INSERT INTO sale_items(sale_id,product_id,barcode,name,quantity,unit_price,unit_cost,total) VALUES(@sale,@id,@barcode,@name,@qty,@price,@cost,@total)",c,tx)){
       q.Parameters.AddWithValue("@sale",saleId);q.Parameters.AddWithValue("@id",i.Id);q.Parameters.AddWithValue("@barcode",i.Barcode);q.Parameters.AddWithValue("@name",i.Name);q.Parameters.AddWithValue("@qty",i.Qty);q.Parameters.AddWithValue("@price",i.Price);q.Parameters.AddWithValue("@cost",i.Cost);q.Parameters.AddWithValue("@total",i.Total);q.ExecuteNonQuery();
      }
      if(i.LineDiscount>0){
       using(var q=new SQLiteCommand("INSERT INTO sale_item_discounts(sale_item_id,sale_id,discount_amount,gross_before) VALUES(last_insert_rowid(),@sale,@discount,@gross)",c,tx)){q.Parameters.AddWithValue("@sale",saleId);q.Parameters.AddWithValue("@discount",i.LineDiscount);q.Parameters.AddWithValue("@gross",i.Gross);q.ExecuteNonQuery();}
      }
      using(var q=new SQLiteCommand("INSERT INTO stock_audit_log(product_id,product_name,barcode,event_type,quantity_before,quantity_after,quantity_delta,reference_type,reference_id,reason) VALUES(@id,@name,@barcode,'VENDA',@before,@after,@delta,'SALE',@sale,'Baixa de estoque no PDV')",c,tx)){
       q.Parameters.AddWithValue("@id",i.Id);q.Parameters.AddWithValue("@name",i.Name);q.Parameters.AddWithValue("@barcode",i.Barcode);q.Parameters.AddWithValue("@before",before);q.Parameters.AddWithValue("@after",before-i.Qty);q.Parameters.AddWithValue("@delta",-i.Qty);q.Parameters.AddWithValue("@sale",saleId);q.ExecuteNonQuery();
      }
     }
     if(paymentParts.Count>0){
      var payments=paymentParts;
      foreach(var part in payments)using(var q=new SQLiteCommand("INSERT INTO sale_payments(sale_id,payment_method,amount) VALUES(@sale,@method,@total)",c,tx)){
       q.Parameters.AddWithValue("@sale",saleId);q.Parameters.AddWithValue("@method",part.Key);q.Parameters.AddWithValue("@total",part.Value);q.ExecuteNonQuery();
      }
     }
     // Pagamentos recebidos na venda parcialmente fiada reduzem somente o saldo pendente.
     if(splitFiado){
      foreach(var part in paymentParts)using(var q=new SQLiteCommand("INSERT INTO credit_payments(sale_id,amount,payment_method,paid_at,note) VALUES(@sale,@amount,@method,@paidAt,@note)",c,tx)){
       q.Parameters.AddWithValue("@sale",saleId);q.Parameters.AddWithValue("@amount",part.Value);
       q.Parameters.AddWithValue("@method",part.Key);q.Parameters.AddWithValue("@paidAt",saleDate);
       q.Parameters.AddWithValue("@note","Pagamento inicial de venda dividida com Fiado");
       if(q.ExecuteNonQuery()!=1)throw new Exception("Falha ao registrar pagamento inicial do Fiado.");
      }
     }
     // Auditoria financeira separada: preserva sales.net_profit histórico e registra
     // a taxa real calculada no instante da venda e por forma de pagamento.
     using(var setup=new SQLiteCommand("CREATE TABLE IF NOT EXISTS sale_payment_fees (id INTEGER PRIMARY KEY AUTOINCREMENT,sale_id INTEGER NOT NULL,payment_method TEXT NOT NULL,base_amount NUMERIC NOT NULL,fee_percent NUMERIC NOT NULL,fee_amount NUMERIC NOT NULL,created_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP)",c,tx))setup.ExecuteNonQuery();
     foreach(var part in paymentParts){
      decimal rate=feeRates.ContainsKey(part.Key)?feeRates[part.Key]:0m;
      decimal fee=PaymentFees.Fee(feeRates,part.Key,part.Value);
      using(var insertFee=new SQLiteCommand("INSERT INTO sale_payment_fees(sale_id,payment_method,base_amount,fee_percent,fee_amount) VALUES(@id,@method,@base,@percent,@fee)",c,tx)){
       insertFee.Parameters.AddWithValue("@id",saleId);
       insertFee.Parameters.AddWithValue("@method",part.Key);
       insertFee.Parameters.AddWithValue("@base",part.Value);
       insertFee.Parameters.AddWithValue("@percent",rate);
       insertFee.Parameters.AddWithValue("@fee",fee);
       insertFee.ExecuteNonQuery();
      }
     }
     if(hasStockContext){
      using(var restore=new SQLiteCommand("UPDATE runtime_operation_context SET authorized=@auth,operation=@operation WHERE id=1",c,tx)){
       restore.Parameters.AddWithValue("@auth",previousAuthorization);
       restore.Parameters.AddWithValue("@operation",previousOperation);
       if(restore.ExecuteNonQuery()!=1)throw new Exception("Falha ao restaurar a proteção do estoque. Venda revertida.");
      }
     }
     tx.Commit();
     // Notifica todas as janelas de Vendas abertas, inclusive lançamentos retroativos.
     foreach(Form window in Application.OpenForms.Cast<Form>().ToArray()){
      var salesWindow=window as ConsultaForm;
      if(salesWindow!=null)try{salesWindow.RefreshAfterRecordedSale();}catch(Exception ex){System.Diagnostics.Debug.WriteLine("Atualização de Vendas: "+ex.Message);}
     }
     ResetSaleDate();cart.Clear();discountMode.SelectedIndex=0;discountInput.Value=0;discountValue=0;discountPercent=false;discountReason="";received.Value=0;customer.Text="Consumidor";Render();code.Focus();
     lastReceiptSaleId=saleId;lastReceiptClient=customerName;lastReceiptTotal=sum;
     OfferSaleReceipt(saleId,customerName,sum);
    }
    }
   }catch(Exception ex){MessageBox.Show(ex.Message,"Venda nao finalizada",MessageBoxButtons.OK,MessageBoxIcon.Error);}
   finally{finishingSale=false;}
  }
 }
}
