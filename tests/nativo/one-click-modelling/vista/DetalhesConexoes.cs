using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

internal static partial class Bancada
{
    static object TestarDetalhesConexoes(object sessao, Dictionary<string,object> dados)
    {
        var opcao=(ImplantacaoSanitaria)Prop(sessao,"Selecionada");
        var montagem=Prop(sessao,"MontagemDesenhada");
        var conexoes=Itens(montagem,"Conexoes");
        var notas=Itens(montagem,"NotasDeCatalogo").Select(Convert.ToString).ToArray();
        var janelaTipo=sessao.GetType().Assembly.GetType("TrichesMEP.Hidro.Janelas.JanelaOneClickModelling",true);
        var pendencias=opcao.Pendencias.Concat(Itens(montagem,"Pendencias").Select(Convert.ToString)).Distinct().ToArray();
        // Este é o construtor do painel usado pelo botão Detalhes. O layout é exercitado na thread WPF do Revit.
        var janela=(Window)janelaTipo.GetMethod("Montar",Stat).Invoke(null,new object[]{opcao.Pecas,new[]{opcao.Rede},pendencias,montagem});
        try
        {
            var conteudo=(FrameworkElement)janela.Content;
            conteudo.Measure(new Size(1020,620)); conteudo.Arrange(new Rect(0,0,1020,620));conteudo.UpdateLayout();
            var abas=((Panel)conteudo).Children.OfType<TabControl>().Single();
            var aba=(TabItem)abas.SelectedItem;
            string cabecalho=Convert.ToString(aba.Header);
            Exigir(cabecalho=="Conexões ("+conexoes.Length+")","Detalhes abriu sem identificar o total de conexões.");
            var painel=(Panel)aba.Content;
            var tabela=painel.Children.OfType<ListView>().Single();
            var colunas=((GridView)tabela.View).Columns;
            var bindings=colunas.Select(c=>((Binding)c.DisplayMemberBinding).Path.Path).ToArray();
            var campos=new[]{"Familia","Tipo","Rede","Bocas","Angulo","Quantidade"};
            Exigir(bindings.SequenceEqual(campos),"As colunas da tabela de conexões perderam seus vínculos.");
            Exigir(Convert.ToString(colunas[4].Header)=="Ângulo","O cabeçalho dos ângulos deve abranger joelhos e derivações.");
            var exibidas=painel.Children.OfType<TextBlock>().Select(x=>x.Text).ToArray();
            Exigir(exibidas.SequenceEqual(notas),"As notas de catálogo não correspondem à montagem exibida.");
            var pt=CultureInfo.GetCultureInfo("pt-BR");
            Func<object,string> rotulo=c=>{
                string rede=Convert.ToString(Prop(c,"Sistema"));
                if(rede=="Ventilacao")rede="Ventilação";
                if(rede=="Servico")rede="Serviço";
                string dns=String.Join(" × ",Itens(c,"DiametrosMm").Select(d=>Convert.ToDouble(d).ToString("0.#",pt)));
                var ang=Prop(c,"AnguloGraus");
                string angulo=ang==null?"—":Convert.ToDouble(ang).ToString("0.#",pt)+"°";
                return String.Join("|",Convert.ToString(Prop(c,"Familia")),Convert.ToString(Prop(c,"Tipo")),rede,dns,angulo);
            };
            var esperado=conexoes.GroupBy(rotulo).ToDictionary(g=>g.Key,g=>g.Count());
            var inventario=new List<object>();
            foreach(var linha in tabela.Items)
            {
                string chave=String.Join("|",campos.Take(5).Select(p=>Convert.ToString(Prop(linha,p))));
                int quantidade=Inteiro(linha,"Quantidade"), prevista;
                Exigir(esperado.TryGetValue(chave,out prevista) && prevista==quantidade,
                    "Tipo, rede, diâmetros, ângulo ou quantidade divergente na tabela de Detalhes: "+chave);
                esperado.Remove(chave);
                inventario.Add(new{familia=Prop(linha,"Familia"),tipo=Prop(linha,"Tipo"),rede=Prop(linha,"Rede"),
                    bocas=Prop(linha,"Bocas"),angulo=Prop(linha,"Angulo"),quantidade});
            }
            Exigir(esperado.Count==0,"Há conexões nativas ausentes na tabela de Detalhes.");
            var desenho=new DrawingVisual();
            using(var dc=desenho.RenderOpen())
            {
                var area=new Rect(0,0,conteudo.ActualWidth,conteudo.ActualHeight);
                dc.DrawRectangle(Brushes.White,null,area); dc.DrawRectangle(new VisualBrush(conteudo),null,area);
            }
            var png=new RenderTargetBitmap((int)Math.Ceiling(conteudo.ActualWidth),(int)Math.Ceiling(conteudo.ActualHeight),96,96,PixelFormats.Pbgra32);
            png.Render(desenho);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(png));
            string caminho=Path.Combine((string)dados["pastaImagens"],"detalhes-conexoes-"+Inteiro(sessao,"Indice")+".png");
            using(var f=File.Create(caminho))encoder.Save(f);
            using(var sha=SHA256.Create())
                return new{aba=cabecalho,colunas=colunas.Select(c=>Convert.ToString(c.Header)).ToArray(),inventario,
                    notasCatalogo=exibidas,arquivo=caminho,sha256=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(caminho))).Replace("-","")};
        }
        finally { janela.Close(); }
    }
}
