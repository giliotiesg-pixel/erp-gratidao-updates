param([Parameter(Mandatory=$true)][string]$Executable)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
# Resolver caminho contra a raiz do repositorio, nao contra CurrentDirectory do teste anterior.
$repoRoot=Split-Path -Parent $PSScriptRoot
$exe=if([IO.Path]::IsPathRooted($Executable)){[IO.Path]::GetFullPath($Executable)}
     else{[IO.Path]::GetFullPath((Join-Path $repoRoot $Executable))}
if(!(Test-Path -LiteralPath $exe)){throw "Executavel de Produtos nao encontrado: $exe"}
[Environment]::CurrentDirectory=[IO.Path]::GetDirectoryName($exe)
$testRoot=Join-Path $env:RUNNER_TEMP ('amzg-produtos-tabulacao-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
$db=Join-Path $testRoot 'produtos.db'
$seed=@'
import sqlite3
import sys
connection=sqlite3.connect(sys.argv[1])
connection.execute("CREATE TABLE products(id INTEGER PRIMARY KEY,barcode TEXT,name TEXT,price REAL,cost REAL,stock REAL,brand TEXT,category TEXT,sold_by_weight INTEGER DEFAULT 0)")
connection.execute("CREATE TABLE runtime_operation_context(id INTEGER PRIMARY KEY, authorized INTEGER NOT NULL, operation TEXT NOT NULL)")
connection.execute("INSERT INTO runtime_operation_context VALUES(1,0,'')")
connection.execute("CREATE TABLE stock_audit_log(product_id INTEGER, product_name TEXT, barcode TEXT, event_type TEXT, quantity_before NUMERIC, quantity_after NUMERIC, quantity_delta NUMERIC, reference_type TEXT, reason TEXT)")
connection.commit()
connection.close()
'@
$seedPath=Join-Path $testRoot 'seed-produtos.py'
[IO.File]::WriteAllText($seedPath,$seed,(New-Object System.Text.UTF8Encoding($false)))
python $seedPath $db
if($LASTEXITCODE -ne 0){throw 'Nao criou SQLite de teste.'}
$asm=[Reflection.Assembly]::LoadFrom($exe)
$type=$asm.GetType('ArmazemGratidao.ProdutosForm',$true)
$products=$null;$timer=$null
$script:done=$false
$script:errorMessage=''
try{
 $products=[Activator]::CreateInstance($type,[object[]]@([string]$db))
 $products.StartPosition='Manual'
 $products.Location=[Drawing.Point]::new(20,20)
 $products.Show()
 [Windows.Forms.Application]::DoEvents()
 $timer=New-Object System.Windows.Forms.Timer
 $timer.Interval=150
 $timer.Add_Tick({
  $dialogs=@([Windows.Forms.Application]::OpenForms | Where-Object {$_.Text -eq 'Cadastrar Produto'})
  if($dialogs.Count -eq 0){return}
  $dlg=$dialogs[0]
  # DoEvents pode reentrar o Tick e executar o cadastro duas vezes.
  $timer.Stop()
  try{
   $fields=@{}
   foreach($key in @('amzgInsertBarcode','amzgInsertName','amzgInsertStock','amzgInsertCost','amzgInsertPrice')){
    $controls=@($dlg.Controls.Find($key,$true))
    if($controls.Count -ne 1){throw "Campo faltando: $key"}
    $fields[$key]=$controls[0]
   }
   $code=$fields['amzgInsertBarcode'];$name=$fields['amzgInsertName']
   $stock=$fields['amzgInsertStock'];$cost=$fields['amzgInsertCost']
   $price=$fields['amzgInsertPrice']
   if($code.TabIndex -ne 0 -or $name.TabIndex -ne 1 -or
      $stock.TabIndex -ne 2 -or $cost.TabIndex -ne 3 -or
      $price.Parent.TabIndex -ne 4 -or $price.TabIndex -ne 0){
    throw 'TAB nao segue Codigo, Descricao, QTD, Custo e Preco.'
   }
   if(@($dlg.Controls.Find('amzgOpenCalculatorModule',$true)).Count -ne 1){
    throw 'Botao Calculadora ausente no cadastro de produtos.'
   }
   if($cost.Text -ne '' -or $price.Text -ne '' -or $stock.Text -ne '0'){throw "Campos iniciais invalidos: custo=[$($cost.Text)] preco=[$($price.Text)] qtd=[$($stock.Text)]"}
   $weighted=@($dlg.Controls.Find('amzgInsertByWeight',$true))[0]
   $weighted.Checked=$true
   $stock.Text='1,250'
   if($stock.Value -ne [decimal]1.25){throw 'Quantidade por peso nao aceita tres casas.'}
   $stock.Text='0'
   $weighted.Checked=$false
   $stock.Text='2,5'
   if($stock.Value -ne [decimal]0){throw 'Quantidade unitaria aceitou fracao.'}
   $stock.Text='0'
   $null=$cost.Focus()
   [Windows.Forms.Application]::DoEvents()
   $null=$dlg.SelectNextControl($cost,$true,$true,$true,$true)
   [Windows.Forms.Application]::DoEvents()
   if(!$price.ContainsFocus){throw 'Ao sair do Custo, o foco pulou o Preco de venda.'}
   $work=[Windows.Forms.Screen]::FromControl($dlg).WorkingArea
   if($dlg.Text -ne 'Cadastrar Produto' -or $dlg.Width -gt $work.Width -or $dlg.Height -gt $work.Height){
    throw 'Cadastro deve manter o titulo e caber no monitor, sem limite compacto antigo.'
   }
   $layout=$price.Parent.Parent.Parent
   $buttons=New-Object 'System.Collections.Generic.List[System.Windows.Forms.Button]'
   $walk=$null
   $walk={
    param($node)
    if($node -is [Windows.Forms.Button]){$buttons.Add($node)}
    foreach($child in $node.Controls){& $walk $child}
   }
   & $walk $dlg
   foreach($caption in @('Procurar','Verificar','Atualizar dados','Cadastrar Produto','Cancelar')){
    if(@($buttons | Where-Object {$_.Text -eq $caption}).Count -ne 1){
     throw "Botao ausente no novo formulario: $caption"
    }
   }
   $fixed=@($dlg.Controls.Find('amzgInsertFixedFooter',$true))
   if($fixed.Count -ne 1 -or $fixed[0].Parent -ne $dlg -or $fixed[0].Dock -ne [Windows.Forms.DockStyle]::Bottom){
    throw 'Rodape Salvar/Cancelar deve ficar fixo na janela, fora da area rolavel.'
   }
   foreach($buttonName in @('amzgInsertSave','amzgInsertCancel')){
    if(@($fixed[0].Controls.Find($buttonName,$true)).Count -ne 1){
     throw "Botao obrigatorio ausente do rodape fixo: $buttonName"
    }
   }
   $barcode=@($dlg.Controls.Find('amzgInsertBarcode',$true))
   $name=@($dlg.Controls.Find('amzgInsertName',$true))
   if($barcode.Count -ne 1 -or $name.Count -ne 1){throw 'Campos de codigo ou descricao ausentes.'}
   if($barcode[0].Width -gt 260){throw 'Campo codigo de barras longo demais.'}
   if($name[0].Width -lt $barcode[0].Width){throw 'Descricao deve ser mais larga que codigo.'}
   $generator=@($dlg.Controls.Find('amzgGenerateBarcode',$true))
   if($generator.Count -ne 1){throw 'Gerador de codigo de barras ausente.'}
   $generator[0].PerformClick()
   $generated=$code.Text
   if($generated -notmatch '^20[0-9]{11}$'){throw "Codigo proprio invalido: $generated"}
   $sum=0
   for($i=0;$i -lt 12;$i++){$sum += [int]::Parse($generated.Substring($i,1)) * $(if($i%2 -eq 0){1}else{3})}
   if(((10-($sum%10))%10) -ne [int]::Parse($generated.Substring(12,1))){throw 'Digito verificador invalido.'}
   $name[0].Text='Teste cadastro preco'
   $stock.Text='10'
   $cost.Text='11,75'
   $price.Text='16,99'
   if($cost.Value -ne [decimal]11.75 -or $price.Value -ne [decimal]16.99){throw 'Conversao de moeda brasileira incorreta.'}
   $gain=@($dlg.Controls.Find('amzgInsertGainPercent',$true))[0]
   $apply=@($dlg.Controls.Find('amzgApplyGain',$true))[0]
   $gain.Value=[decimal]50
   if($price.Value -ne [decimal]16.99){throw 'Preco manual foi alterado sem aplicar percentual.'}
   $apply.PerformClick()
   if($price.Value -ne [decimal]17.63){throw 'Percentual manual nao foi aplicado corretamente.'}
   $price.Value=[decimal]16.99
   $null=$cost.Focus()
   [Windows.Forms.Application]::DoEvents()
   if($price.Value -ne [decimal]16.99){throw 'Preco manual foi alterado pelo markup.'}
   $timer.Stop()
   $save=@($fixed[0].Controls.Find('amzgInsertSave',$true))[0]
   $save.PerformClick()
   if($dlg.DialogResult -ne [Windows.Forms.DialogResult]::OK){throw 'Cadastro nao foi salvo.'}
   $script:done=$true
  }catch{$script:errorMessage=$_.Exception.Message}
  finally{
   $timer.Stop()
   if(!$dlg.IsDisposed -and $dlg.DialogResult -ne [Windows.Forms.DialogResult]::OK){$dlg.DialogResult=[Windows.Forms.DialogResult]::Cancel;$dlg.Close()}
  }
 })
 $timer.Start()
 $products.OpenNewProduct('')
 if($script:errorMessage){throw $script:errorMessage}
 if(!$script:done){throw 'Janela Cadastrar Produto nao foi testada.'}
 $verify=@'
import sqlite3,sys
c=sqlite3.connect(sys.argv[1])
p=c.execute("SELECT id,price,cost,stock FROM products WHERE name='Teste cadastro preco'").fetchone()
assert p is not None and tuple(p[1:])==(16.99,11.75,10),p
assert c.execute("SELECT quantity_before,quantity_added,quantity_after FROM product_quantity_movements WHERE product_id=?",(p[0],)).fetchone()==(0,10,10)
assert c.execute("SELECT quantity_delta FROM stock_audit_log WHERE product_id=?",(p[0],)).fetchone()==(10,)
assert c.execute("SELECT authorized FROM runtime_operation_context WHERE id=1").fetchone()==(0,)
'@
 [IO.File]::WriteAllText($seedPath,$verify,(New-Object System.Text.UTF8Encoding($false)))
 python $seedPath $db
 if($LASTEXITCODE -ne 0){throw 'Valores persistidos ou auditoria do cadastro incorretos.'}
 # Os dois comandos de estoque precisam estar visiveis no modulo Produtos normal.
 $flags=[Reflection.BindingFlags]::Instance -bor [Reflection.BindingFlags]::NonPublic
 $load=$type.GetMethod('LoadProducts',$flags)
 if($null -eq $load){throw 'Metodo LoadProducts ausente.'}
 $load.Invoke($products,@())
 [Windows.Forms.Application]::DoEvents()
 $toolbar=@($products.Controls.Find('amzgProductsActionBar',$true))
 $addButton=@($products.Controls.Find('amzgProductsAddQuantity',$true))
 $correctButton=@($products.Controls.Find('amzgProductsCorrectQuantity',$true))
 if($toolbar.Count -ne 1 -or $addButton.Count -ne 1 -or $correctButton.Count -ne 1){throw 'Barra de estoque ou botoes de QTD ausentes.'}
 if(!$addButton[0].Visible -or !$correctButton[0].Visible -or
    $addButton[0].Parent -ne $toolbar[0] -or $correctButton[0].Parent -ne $toolbar[0]){
  throw 'Adicionar QTD e Corrigir QTD atual precisam ficar visiveis na barra principal.'
 }
 $gridField=$type.GetField('grid',$flags)
 $grid=$gridField.GetValue($products)
 if($grid.Rows.Count -lt 1){throw 'Produto de teste nao apareceu na lista.'}
 $grid.CurrentCell=$grid.Rows[0].Cells['descricao']
 # Entrada de unidade: quantidade inteira, soma ao saldo e gera backup + auditoria.
 $script:quantityDialogSeen=$false;$script:quantityConfirmSent=$false;$script:quantityCompleted=$false
 $script:quantityTestError=''
 $stockTimer=New-Object System.Windows.Forms.Timer
 $stockTimer.Interval=100
 $stockTimer.Add_Tick({
  try{
   $dialogs=@([Windows.Forms.Application]::OpenForms | Where-Object {$_.Text -eq 'Adicionar QTD ao estoque'})
   if($dialogs.Count -gt 0 -and !$script:quantityDialogSeen){
    $script:quantityDialogSeen=$true;$dlg=$dialogs[0]
    $q=@($dlg.Controls.Find('amzgAddQuantityValue',$true))[0]
    $why=@($dlg.Controls.Find('amzgAddQuantityReason',$true))[0]
    $save=@($dlg.Controls.Find('amzgAddQuantityConfirm',$true))[0]
    if($q.DecimalPlaces -ne 0){throw 'Produto unitario aceitou casas decimais na entrada.'}
    $q.Value=[decimal]3;$why.Text='Teste automatico de entrada'
    $save.PerformClick()
    $script:quantityCompleted=$true
   }elseif($script:quantityDialogSeen -and !$script:quantityConfirmSent){
    $script:quantityConfirmSent=$true
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
   }
  }catch{$script:quantityTestError=$_.Exception.Message}
 })
 $stockTimer.Start()
 $addButton[0].PerformClick()
 $stockTimer.Stop();$stockTimer.Dispose()
 if($script:quantityTestError){throw $script:quantityTestError}
 if(!$script:quantityCompleted){throw 'Entrada de QTD nao concluiu pelo botao visivel.'}
 # Conferencia fisica permite reduzir o saldo, exige motivo e registra o ajuste.
 $script:correctDialogSeen=$false;$script:correctDialogClosed=$false;$script:correctConfirmSent=$false
 $script:correctTestError=''
 $stockTimer=New-Object System.Windows.Forms.Timer
 $stockTimer.Interval=100
 $stockTimer.Add_Tick({
  try{
   $dialogs=@([Windows.Forms.Application]::OpenForms | Where-Object {$_.Text -eq 'Conferir estoque real'})
   if($dialogs.Count -gt 0 -and !$script:correctDialogSeen){
    $script:correctDialogSeen=$true;$dlg=$dialogs[0]
    $q=@($dlg.Controls.Find('amzgCorrectQuantityValue',$true))[0]
    $why=@($dlg.Controls.Find('amzgCorrectQuantityReason',$true))[0]
    $save=@($dlg.Controls.Find('amzgCorrectQuantityConfirm',$true))[0]
    if($q.DecimalPlaces -ne 0){throw 'Correcao de produto unitario nao usa quantidade inteira.'}
    $q.Value=[decimal]8;$why.Text='Contagem fisica automatizada'
    $save.PerformClick()
    $script:correctDialogClosed=$true
   }elseif($script:correctDialogClosed -and !$script:correctConfirmSent){
    $script:correctConfirmSent=$true
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
   }
  }catch{$script:correctTestError=$_.Exception.Message}
 })
 $stockTimer.Start()
 $correctButton[0].PerformClick()
 $stockTimer.Stop();$stockTimer.Dispose()
 if($script:correctTestError){throw $script:correctTestError}
 if(!$script:correctDialogSeen -or !$script:correctConfirmSent){throw 'Correcao de QTD nao concluiu pelo botao visivel.'}
 # Marcar o mesmo produto como vendido por peso e verificar precisao de tres casas.
 $weightSeed=@'
import sqlite3,sys
c=sqlite3.connect(sys.argv[1])
c.execute("UPDATE products SET sold_by_weight=1 WHERE name='Teste cadastro preco'")
c.commit()
'@
 [IO.File]::WriteAllText($seedPath,$weightSeed,(New-Object System.Text.UTF8Encoding($false)))
 python $seedPath $db
 if($LASTEXITCODE -ne 0){throw 'Nao conseguiu preparar produto por peso.'}
 [Windows.Forms.Application]::DoEvents()
 $grid.CurrentCell=$grid.Rows[0].Cells['descricao']
 $script:weightedDialogSeen=$false;$script:weightedConfirmSent=$false;$script:weightedCompleted=$false
 $script:weightedTestError=''
 $stockTimer=New-Object System.Windows.Forms.Timer
 $stockTimer.Interval=100
 $stockTimer.Add_Tick({
  try{
   $dialogs=@([Windows.Forms.Application]::OpenForms | Where-Object {$_.Text -eq 'Adicionar QTD ao estoque'})
   if($dialogs.Count -gt 0 -and !$script:weightedDialogSeen){
    $script:weightedDialogSeen=$true;$dlg=$dialogs[0]
    $q=@($dlg.Controls.Find('amzgAddQuantityValue',$true))[0]
    $why=@($dlg.Controls.Find('amzgAddQuantityReason',$true))[0]
    $save=@($dlg.Controls.Find('amzgAddQuantityConfirm',$true))[0]
    if($q.DecimalPlaces -ne 3){throw 'Produto por peso nao permite tres casas decimais.'}
    $q.Value=[decimal]0.125;$why.Text='Teste automatico de entrada por peso'
    $save.PerformClick()
    $script:weightedCompleted=$true
   }elseif($script:weightedDialogSeen -and !$script:weightedConfirmSent){
    $script:weightedConfirmSent=$true
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
   }
  }catch{$script:weightedTestError=$_.Exception.Message}
 })
 $stockTimer.Start()
 $addButton[0].PerformClick()
 $stockTimer.Stop();$stockTimer.Dispose()
 if($script:weightedTestError){throw $script:weightedTestError}
 if(!$script:weightedCompleted){throw 'Entrada fracionada de produto por peso nao concluiu.'}
 $script:weightedCorrectSeen=$false;$script:weightedCorrectClosed=$false;$script:weightedCorrectConfirmSent=$false
 $script:weightedCorrectError=''
 $stockTimer=New-Object System.Windows.Forms.Timer
 $stockTimer.Interval=100
 $stockTimer.Add_Tick({
  try{
   $dialogs=@([Windows.Forms.Application]::OpenForms | Where-Object {$_.Text -eq 'Conferir estoque real'})
   if($dialogs.Count -gt 0 -and !$script:weightedCorrectSeen){
    $script:weightedCorrectSeen=$true;$dlg=$dialogs[0]
    $q=@($dlg.Controls.Find('amzgCorrectQuantityValue',$true))[0]
    $why=@($dlg.Controls.Find('amzgCorrectQuantityReason',$true))[0]
    $save=@($dlg.Controls.Find('amzgCorrectQuantityConfirm',$true))[0]
    if($q.DecimalPlaces -ne 3){throw 'Correcao de produto por peso nao permite tres casas.'}
    $q.Value=[decimal]8.250;$why.Text='Contagem fisica por peso'
    $save.PerformClick()
    $script:weightedCorrectClosed=$true
   }elseif($script:weightedCorrectClosed -and !$script:weightedCorrectConfirmSent){
    $script:weightedCorrectConfirmSent=$true
    [Windows.Forms.SendKeys]::SendWait('{ENTER}')
   }
  }catch{$script:weightedCorrectError=$_.Exception.Message}
 })
 $stockTimer.Start()
 $correctButton[0].PerformClick()
 $stockTimer.Stop();$stockTimer.Dispose()
 if($script:weightedCorrectError){throw $script:weightedCorrectError}
 if(!$script:weightedCorrectSeen -or !$script:weightedCorrectConfirmSent){throw 'Correcao fracionada de produto por peso nao concluiu.'}
 $finalVerify=@'
import sqlite3,sys
c=sqlite3.connect(sys.argv[1])
p=c.execute("SELECT id,stock FROM products WHERE name='Teste cadastro preco'").fetchone()
assert p is not None and abs(p[1]-8.25)<0.000001,p
rows=c.execute("SELECT event_type,quantity_before,quantity_after,quantity_delta FROM stock_audit_log WHERE product_id=? ORDER BY rowid",(p[0],)).fetchall()
assert len(rows)==5,rows
assert rows[0][0]=='ENTRADA_QTD' and tuple(rows[0][1:])==(0,10,10),rows
assert rows[1][0]=='ENTRADA_QTD' and tuple(rows[1][1:])==(10,13,3),rows
assert rows[2][0]=='AJUSTE_MANUAL' and tuple(rows[2][1:])==(13,8,-5),rows
assert rows[3][0]=='ENTRADA_QTD' and abs(rows[3][1]-8)<0.000001 and abs(rows[3][2]-8.125)<0.000001 and abs(rows[3][3]-0.125)<0.000001,rows
assert rows[4][0]=='AJUSTE_MANUAL' and abs(rows[4][1]-8.125)<0.000001 and abs(rows[4][2]-8.25)<0.000001 and abs(rows[4][3]-0.125)<0.000001,rows
assert c.execute("SELECT COUNT(*) FROM product_quantity_movements WHERE product_id=?",(p[0],)).fetchone()[0]==3
assert c.execute("SELECT authorized,operation FROM runtime_operation_context WHERE id=1").fetchone()==(0,'')
'@
 [IO.File]::WriteAllText($seedPath,$finalVerify,(New-Object System.Text.UTF8Encoding($false)))
 python $seedPath $db
 if($LASTEXITCODE -ne 0){throw 'Quantidade final, historico ou auditoria de estoque incorretos.'}
 $backupDir=Join-Path $testRoot 'Backups'
 $backupCount=@(Get-ChildItem -LiteralPath $backupDir -Filter '*.db' -ErrorAction SilentlyContinue).Count
 Write-Host ("Backups de estoque encontrados: {0} em {1}" -f $backupCount,$backupDir)
 # Quatro alteracoes foram executadas neste teste: duas entradas e duas correcoes.
 if($backupCount -lt 4){throw 'Backup validado ausente antes de uma ou mais alteracoes de estoque.'}
 Write-Host 'QUANTIDADE OK: botoes visiveis, entrada e correcao auditadas, unidade inteira e peso fracionado.'
}finally{
 if($null -ne $timer){$timer.Stop();$timer.Dispose()}
 if($null -ne $stockTimer){$stockTimer.Stop();$stockTimer.Dispose()}
 if($null -ne $products){$products.Close();$products.Dispose()}
 if(Test-Path $testRoot){Remove-Item -LiteralPath $testRoot -Recurse -Force}
}
