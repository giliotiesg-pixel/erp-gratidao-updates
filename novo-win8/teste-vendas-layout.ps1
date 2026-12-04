param(
 [Parameter(Mandatory=$true)][string]$Executable,
 [Parameter(Mandatory=$true)][string]$PreviewFile
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$exe=[IO.Path]::GetFullPath($Executable)
$preview=[IO.Path]::GetFullPath($PreviewFile)
if(!(Test-Path $exe)){throw "Executavel nao encontrado: $exe"}
$folder=[IO.Path]::GetDirectoryName($preview)
[IO.Directory]::CreateDirectory($folder) | Out-Null
$db=Join-Path $folder 'teste-vendas-descartavel.db'
if(Test-Path $db){Remove-Item -LiteralPath $db -Force}
$python=@'
import sys,sqlite3,datetime
conn=sqlite3.connect(sys.argv[1])
conn.executescript("""
CREATE TABLE sales (id INTEGER PRIMARY KEY, created_at TEXT, customer_name TEXT, payment_method TEXT, gross_total REAL);
CREATE TABLE sale_items (id INTEGER PRIMARY KEY,sale_id INTEGER,barcode TEXT,name TEXT,quantity REAL,unit_price REAL,total REAL);
""")
today=datetime.datetime.now().strftime("%Y-%m-%d")
conn.execute("INSERT INTO sales VALUES (1924,?,?,?,?)",(today+" 20:55:02","Cliente de teste","Dinheiro",56.24))
conn.execute("INSERT INTO sales VALUES (1923,?,?,?,?)",(today+" 20:21:45","Consumidor","Pix",31.48))
yesterday=(datetime.datetime.now()-datetime.timedelta(days=1)).strftime("%Y-%m-%d")
older=(datetime.datetime.now()-datetime.timedelta(days=2)).strftime("%Y-%m-%d")
conn.execute("INSERT INTO sales VALUES (1922,?,?,?,?)",(yesterday+" 10:00:00","Cliente A","Dinheiro",10.00))
conn.execute("INSERT INTO sales VALUES (1921,?,?,?,?)",(yesterday+" 15:00:00","Cliente B","Fiado",20.00))
conn.execute("INSERT INTO sales VALUES (1920,?,?,?,?)",(older+" 10:00:00","Cliente C","Pix",500.00))
retro=(datetime.datetime.now()-datetime.timedelta(days=3)).strftime("%Y-%m-%d")
# Inserida por ultimo, mas de data anterior as demais.
conn.execute("INSERT INTO sales VALUES (1925,?,?,?,?)",(retro+" 09:10:00","Cliente retroativo","Dinheiro",5.00))
conn.execute("INSERT INTO sale_items VALUES (1,1924,?,?,?,?,?)",("78901","Refrigerante de teste 2 L",2,6.50,13.00))
conn.execute("INSERT INTO sale_items VALUES (2,1924,?,?,?,?,?)",("78902","Biscoito de teste",3,14.413333,43.24))
conn.execute("INSERT INTO sale_items VALUES (3,1923,?,?,?,?,?)",("78903","Agua de teste",4,7.87,31.48))
conn.commit()
conn.close()
'@
$pythonFile=Join-Path $folder 'preparar-vendas-descartaveis.py'
[IO.File]::WriteAllText($pythonFile,$python,(New-Object System.Text.UTF8Encoding($false)))
python $pythonFile $db
if($LASTEXITCODE -ne 0 -or !(Test-Path $db)){throw 'Banco SQLite descartavel nao criado'}
[Environment]::CurrentDirectory=[IO.Path]::GetDirectoryName($exe)
[Windows.Forms.Application]::EnableVisualStyles()
$assembly=[Reflection.Assembly]::LoadFrom($exe)
$mainType=$assembly.GetType('ArmazemGratidao.MainForm',$true)
$salesType=$assembly.GetType('ArmazemGratidao.ConsultaForm',$true)
$main=$null
$form=$null
try{
 $main=[Activator]::CreateInstance($mainType)
 $constructor=$salesType.GetConstructor([Type[]]@([string],[bool]))
 if($null -eq $constructor){throw 'ConsultaForm nao possui construtor (string, bool).'}
 $form=$constructor.Invoke([object[]]@([string]$db,[bool]$false))
 $form.StartPosition='Manual'
 $form.Location=[Drawing.Point]::new(30,30)
 $form.Size=[Drawing.Size]::new(1280,780)
 $attach=$mainType.GetMethod('AddBackToMenu',[Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance)
 if($null -eq $attach){throw 'Nao existe retorno padrao ao Inicio.'}
 $attach.Invoke($main,[object[]]@($form)) | Out-Null
 $form.Show()
 [Windows.Forms.Application]::DoEvents()
 foreach($name in @('amzgSalesLayout','amzgSalesBanner','amzgSalesNavigation',
  'amzgSalesFilters','amzgSalesListPanel','amzgSalesDoubleClickHint','amzgSalesTotalsBar',
  'amzgSalesNewSale','amzgSalesToday','amzgSalesPrevious','amzgSalesEdit',
  'amzgSalesDelete','amzgSalesReports','amzgSalesSearch','amzgSalesUpdate',
  'amzgSalesBackSlot','amzgBackBar')){
  if(@($form.Controls.Find($name,$true)).Count -ne 1){throw "Controle obrigatorio ausente: $name"}
 }
 $back=@($form.Controls.Find('amzgSalesBackSlot',$true))[0]
 if($back.Controls.Count -lt 1 -or
    $back.Parent.GetType().Name -ne 'TableLayoutPanel'){
  throw 'Voltar ao Menu Inicial nao esta na primeira linha superior.'
 }
 $grid=@($form.Controls.Find('amzgSalesListPanel',$true))[0].Controls |
  Where-Object {$_.GetType().Name -eq 'DataGridView'} | Select-Object -First 1
 if($null -eq $grid -or $grid.Rows.Count -lt 2){throw 'Lista de vendas vazia.'}
 if(@($form.Controls.Find('amzgSalesDetailPanel',$true)).Count -ne 0 -or @($form.Controls.Find('amzgSalesBannerTotals',$true)).Count -ne 0){throw 'Detalhes ou totais ainda ocupam painel principal.'}
 $left=$form.Controls.Find('amzgSalesListPanel',$true)[0]
 $layout=$form.Controls.Find('amzgSalesLayout',$true)[0]
 if($left.Width -lt ($layout.ClientSize.Width-40)){throw 'Lista nao ocupa largura total.'}
 $visible=@($grid.Columns | Where-Object {$_.Visible})
 if($visible.Count -ne 6 -or $grid.Columns['amzgSaleChecked'].ReadOnly -or $grid.Columns['amzgSaleChecked'].DisplayIndex -ne 0){throw 'Coluna de selecao ausente ou bloqueada.'}
 foreach($column in $grid.Columns){if($column.Name -ne 'amzgSaleChecked' -and !$column.ReadOnly){throw 'Coluna de dados editavel indevidamente.'}}
 $all=$form.Controls.Find('amzgSalesSelectAll',$true)[0]
 $clear=$form.Controls.Find('amzgSalesClearSelection',$true)[0]
 $batch=$form.Controls.Find('amzgSalesBatchDate',$true)[0]
 if(!$all -or !$clear -or !$batch -or $batch.Enabled){throw 'Selecao inicial invalida.'}
 $all.PerformClick()
 if(@($grid.Rows | Where-Object {$_.Cells['amzgSaleChecked'].Value -eq $true}).Count -ne 2 -or !$batch.Enabled){throw 'Marcar todas nao funcionou.'}
 $clear.PerformClick()
 if(@($grid.Rows | Where-Object {$_.Cells['amzgSaleChecked'].Value -eq $true}).Count -ne 0 -or $batch.Enabled){throw 'Desmarcar todas nao funcionou.'}
 $flags=[Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance
 $form.Controls.Find('amzgSalesPrevious',$true)[0].PerformClick()
 [Windows.Forms.Application]::DoEvents()
 # A data e hora mandam na ordenacao, nao o numero de insercao.
 # Descobrir o campo de ordem pelo DisplayIndex; PowerShell 5.1 usa ANSI.
 $seqCol=@($grid.Columns | Where-Object {$_.Visible -and $_.DisplayIndex -eq 1})[0]
 if($null -eq $seqCol -or $grid.Rows.Count -ne 4 -or
    [long]$grid.Rows[0].Cells['venda'].Value -ne 1925 -or
    [long]$grid.Rows[3].Cells['venda'].Value -ne 1921 -or
    [long]$grid.Rows[0].Cells[$seqCol.Index].Value -ne 1){
  throw 'Venda retroativa nao foi posicionada antes das vendas mais recentes.'
 }
 $headerDay=$salesType.GetField('headerToday',$flags).GetValue($form)
 $labelDay=$salesType.GetField('headerDayCaption',$flags).GetValue($form)
 $footerDay=$salesType.GetField('footerToday',$flags).GetValue($form)
 if($headerDay.Text -notmatch 'R\$\s*30[,.]00' -or $labelDay.Text -ne 'Total da Data' -or
  $footerDay.Text -notmatch '30[,.]00'){throw "Data anterior incorreta: $($headerDay.Text) / $($footerDay.Text)"}
 $picker=$salesType.GetField('dateFilter',$flags).GetValue($form)
 $picker.Value=[DateTime]::Today.AddDays(-2)
 [Windows.Forms.Application]::DoEvents()
 if($headerDay.Text -notmatch 'R\$\s*500[,.]00' -or $grid.Rows.Count -ne 1){
  throw "Filtro de data nao atualizou o total: $($headerDay.Text) / linhas=$($grid.Rows.Count)"
 }
 # A data pode ser trocada repetidas vezes sem voltar ao botao Vendas Anteriores.
 $picker.Value=[DateTime]::Today.AddDays(-1)
 [Windows.Forms.Application]::DoEvents()
 if($headerDay.Text -notmatch 'R\$\s*30[,.]00' -or $grid.Rows.Count -ne 2){
  throw "Segunda selecao de data anterior incorreta: $($headerDay.Text)"
 }
 $form.Controls.Find('amzgSalesToday',$true)[0].PerformClick()
 [Windows.Forms.Application]::DoEvents()
 if($headerDay.Text -notmatch 'R\$\s*87[,.]72'){throw "Retorno ao dia atual incorreto: $($headerDay.Text)"}
 # Abrir exatamente a janela Produtos da venda e verificar cabecalhos com
 # resolucoes diferentes; o teste anterior so abria o modulo principal.
 $factory=$salesType.GetMethod('BuildSaleItemsWindow',$flags)
 if($null -eq $factory){throw 'Janela de produtos por venda nao permite teste real.'}
 $detail=$factory.Invoke($form,[object[]]@([long]1924))
 try{
  $detail.Show($form)
  [Windows.Forms.Application]::DoEvents()
  $title=@($detail.Controls.Find('amzgSalesItemsHeader',$true))
  $body=@($detail.Controls.Find('amzgSalesItemsBody',$true))
  $rows=@($detail.Controls.Find('amzgSalesItemsGrid',$true))
  $calc=@($detail.Controls.Find('amzgCalculatorShortcutBar',$false))
  if($title.Count -ne 1 -or $body.Count -ne 1 -or
     $rows.Count -ne 1 -or $calc.Count -ne 1){
   throw 'Faltam cabecalho, tabela, corpo ou barra da calculadora da venda.'
  }
  foreach($name in @("amzgSalesDetailAction0","amzgSalesDetailAction1","amzgSalesDetailAction2","amzgSalesDetailAction3","amzgSalesDetailAction4","amzgSalesDetailAction5","amzgSalesDetailAction6","amzgSalesDetailAction7","amzgSalesDetailSave","amzgSalesDetailClose")){if(@($detail.Controls.Find($name,$true)).Count -ne 1){throw "Acao de detalhe ausente: $name"}}
  $addButton=$detail.Controls.Find('amzgSalesDetailAction6',$true)[0]
  if($addButton.Text -ne 'Inserir produto' -or !$addButton.Visible){throw 'Inserir produto nao esta na janela de detalhes.'}
  $saleGrid=$rows[0]
  foreach($w in @(670,850,1020)){
   $detail.Size=[Drawing.Size]::new($w,560)
   [Windows.Forms.Application]::DoEvents()
   if(!$title[0].Visible -or !$saleGrid.Visible -or
      !$saleGrid.ColumnHeadersVisible -or $saleGrid.ColumnHeadersHeight -lt 45){
    throw "Venda secundaria $w pixels: titulos de colunas ocultos."
   }
   $headerY=$detail.PointToClient($title[0].PointToScreen([Drawing.Point]::Empty)).Y
   $tableY=$detail.PointToClient($saleGrid.PointToScreen([Drawing.Point]::Empty)).Y
   $calcY=$detail.PointToClient($calc[0].PointToScreen([Drawing.Point]::Empty)).Y
   $calcBottom=$calcY+$calc[0].Height
   if($headerY -lt $calcBottom -or
      $tableY -lt $headerY+$title[0].Height){
    throw "Venda secundaria $w pixels: calculadora, cabecalho e tabela sobrepostos."
   }
   if($saleGrid.Rows.Count -ne 2 -or @($saleGrid.Columns | Where-Object {$_.Visible}).Count -ne 5){
    throw 'Venda secundaria: produtos ou colunas ausentes.'
   }
   # Windows PowerShell 5.1 le scripts UTF-8 sem BOM usando codificacao ANSI.
   # Validar indices e titulos efetivamente renderizados, sem literais acentuados.
   for($i=0;$i -lt 5;$i++){
    $column=@($saleGrid.Columns | Where-Object {$_.Visible} | Sort-Object DisplayIndex)[$i]
    if($null -eq $column -or !$column.Visible -or $column.Width -lt 80 -or
       [string]::IsNullOrWhiteSpace($column.HeaderText)){
     throw "Venda secundaria $w pixels: coluna indice $i escondida/sem titulo."
    }
   }
   $last=@($saleGrid.Columns | Where-Object {$_.Visible} | Sort-Object DisplayIndex)[4]
   $rect=$saleGrid.GetColumnDisplayRectangle($last.Index,$true)
   if($rect.Width -lt 80 -or $rect.Right -gt $saleGrid.ClientSize.Width+2){
    throw "Venda secundaria $w pixels: coluna Valor cortada."
   }
   Write-Host "ITENS DA VENDA OK: cabecalho, cinco colunas e botoes em $w pixels."
  }
  $detail.Size=[Drawing.Size]::new(850,560)
  [Windows.Forms.Application]::DoEvents()
  $pic=[Drawing.Bitmap]::new($detail.ClientSize.Width,$detail.ClientSize.Height)
  try{
   $detail.DrawToBitmap($pic,[Drawing.Rectangle]::new(
    [Drawing.Point]::Empty,$detail.ClientSize))
   $imagePath=Join-Path $folder 'Previa-Vendas-Produtos-Da-Venda.png'
   $pic.Save($imagePath,[Drawing.Imaging.ImageFormat]::Png)
   if((Get-Item $imagePath).Length -lt 5000){throw 'Previa do dialogo de venda vazia.'}
  }finally{$pic.Dispose()}
 }finally{
  if($null -ne $detail){try{$detail.Close()}catch{};$detail.Dispose()}
 }
 $snapshot=[Drawing.Bitmap]::new($form.ClientSize.Width,$form.ClientSize.Height)
 try{
  $form.DrawToBitmap($snapshot,[Drawing.Rectangle]::new([Drawing.Point]::Empty,$form.ClientSize))
  $snapshot.Save($preview,[Drawing.Imaging.ImageFormat]::Png)
 }finally{$snapshot.Dispose()}
 if((Get-Item -LiteralPath $preview).Length -lt 15000){
  throw 'Captura do modulo de Vendas incompleta.'
 }
 # Teste financeiro em banco descartavel: lote, data isolada, hora isolada e rollback.
 $apply=$salesType.GetMethod('ApplyBulkSaleDate',$flags)
 if(!$apply){throw 'Rotina de lote ausente.'}
 $today=[DateTime]::Today.ToString('yyyy-MM-dd')
 $dest=[DateTime]::Today.AddDays(-10)
 $ids=[long[]]@(1924,1923)
 $old=[string[]]@("$today 20:55:02","$today 20:21:45")
 $result=$apply.Invoke($form,[object[]]@($ids,$old,$dest,[TimeSpan]::Zero,$true,$false))
 if($result -ne 2){throw 'Lote de data nao corrigiu duas vendas.'}
 $newDay=$dest.ToString('yyyy-MM-dd')
 $after=[string[]]@("$newDay 20:55:02","$newDay 20:21:45")
 $failed=$false
 try{$null=$apply.Invoke($form,[object[]]@($ids,[string[]]@($after[0],"1900-01-01 00:00:00"),$dest,[TimeSpan]::FromHours(8),$false,$true))}catch{$failed=$true}
 if(!$failed){throw 'Lote obsoleto deveria ser rejeitado.'}
 $result=$apply.Invoke($form,[object[]]@([long[]]@(1924),[string[]]@($after[0]),$dest,[TimeSpan]::FromHours(9),$false,$true))
 if($result -ne 1){throw 'Correcao isolada de horario falhou.'}
 $verify=@'
import sys,sqlite3
db=sqlite3.connect(sys.argv[1])
day=sys.argv[2]
assert db.execute("select id,created_at,gross_total from sales where id in (1923,1924) order by id").fetchall()==[(1923,day+" 20:21:45",31.48),(1924,day+" 09:00:00",56.24)]
assert db.execute("select count(*) from sales_edit_audit where action='ALTERAR_DATA_HORA_LOTE'").fetchone()[0]==3
assert db.execute("select count(*) from sale_items").fetchone()[0]==3
assert db.execute("select count(*) from sales").fetchone()[0]==6
'@
 $verifyFile=Join-Path $folder 'verificar-data-lote.py'
 [IO.File]::WriteAllText($verifyFile,$verify,(New-Object System.Text.UTF8Encoding($false)))
 python $verifyFile $db $newDay
 if($LASTEXITCODE -ne 0){throw 'Lote modificou dados inesperados.'}
 if(@(Get-ChildItem $folder -Filter 'teste-vendas-descartavel.db.antes-correcao-lote-*.db').Count -lt 2){throw 'Backup de lote ausente.'}
 Write-Host 'LOTE OK: data, hora, backup, auditoria e rollback.'
 Write-Host "VENDAS OK: lista integral, cinco colunas, detalhes em janela separada, retorno superior e filtros preservados."
 Write-Host "PREVIA MODULO VENDAS: $preview"
}finally{
 if($null -ne $form){try{$form.Close()}catch{};$form.Dispose()}
 if($null -ne $main){try{$main.Close()}catch{};$main.Dispose()}
}
