# Duas contribuições e ventilação de banheiro coletivo

Na planta de QA do Urbitá, o ensaio copia a bacia e a caixa sifonada com sete entradas. Duas cópias da família de ponto de esgoto de parede representam as descargas dos lavatórios. Um tubo sanitário DN 40 liga fisicamente o primeiro ponto a uma entrada da caixa. O segundo fica livre. A bancada retira o primeiro ponto da seleção para conferir a recusa de contribuição externa, depois seleciona as quatro peças e executa One Click Modelling.

Na revisão que expõe `EntradaCaixaSanitaria.FontesLigadas`, o teste exige que o ID do lavatório esteja registrado na boca conectada. Cada alternativa precisa encaminhar esse aparelho à mesma boca e o segundo a outra entrada da caixa. A coluna de ventilação DN 100 fica deslocada 1.287 mm em X e −963 mm em Y em relação a uma espera. O recibo mostra as cotas reais de chegada.

```powershell
& .\tests\nativo\one-click-modelling\comercial\rodar.ps1 -PastaBuild $build -PastaTrabalho $evidencias -Ponte $ponte -PastaQa $pastaDaPonte
```

O grupo de transações é revertido antes da comparação de quadros. A bancada confirma a remoção das instâncias temporárias, as ligações das fontes e o estado do arquivo. Em seguida reapresenta as opções geradas pelo comando e os desenhos de família capturados na vista, aguarda o desenho da primeira e da segunda alternativa e fecha restaurando seleção e câmera. Os arquivos `abrir.json`, `quadros.json` e `fechar.json` ficam sob `PastaTrabalho`. A opção `-Compilar` permite conferir o build sem usar o Revit.
