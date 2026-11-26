using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>Cria a aba, os painéis e os botões a partir de um FaixaDef.</summary>
    public static class Faixa
    {
        public static void Criar(UIControlledApplication app, FaixaDef def, string pastaIcones)
        {
            try
            {
                app.CreateRibbonTab(def.Aba);
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException ex)
            {
                RegistroLoader.Info("Aba " + def.Aba + " já existia: " + ex.Message);
            }

            var caminhoLoader = typeof(Faixa).Assembly.Location;
            foreach (var nomePainel in def.Paineis)
            {
                var painel = app.CreateRibbonPanel(def.Aba, nomePainel);
                foreach (var grupo in def.Grupos(nomePainel))
                {
                    try
                    {
                        Adicionar(painel, grupo, caminhoLoader, pastaIcones);
                    }
                    catch (Exception ex)
                    {
                        RegistroLoader.Erro("Falha ao criar o botão " + string.Join(", ", grupo.Select(b => b.Id)) + ".", ex);
                    }
                }
            }
        }

        static void Adicionar(RibbonPanel painel, List<BotaoDef> grupo, string caminhoLoader, string pastaIcones)
        {
            if (grupo[0].Formato == FaixaDef.FormatoLista)
            {
                var dadosLista = new PulldownButtonData("TrichesMEPHidro_" + grupo[0].Id, grupo[0].Texto);
                Imagens(dadosLista, grupo[0], pastaIcones);
                var lista = (PulldownButton)painel.AddItem(dadosLista);
                string anterior = null;
                foreach (var item in grupo[0].Itens)
                {
                    if (anterior != null && item.Grupo != anterior) lista.AddSeparator();
                    anterior = item.Grupo;
                    lista.AddPushButton(Dados(item, caminhoLoader, pastaIcones));
                }
                return;
            }
            var dados = grupo.Select(b => Dados(b, caminhoLoader, pastaIcones)).ToList();
            if (dados.Count == 1) painel.AddItem(dados[0]);
            else if (dados.Count == 2) painel.AddStackedItems(dados[0], dados[1]);
            else painel.AddStackedItems(dados[0], dados[1], dados[2]);
        }

        static PushButtonData Dados(BotaoDef botao, string caminhoLoader, string pastaIcones)
        {
            var dados = new PushButtonData("TrichesMEPHidro_" + botao.Id, botao.Texto, caminhoLoader, "TrichesMEP.Hidro.Loader.Cmd_" + botao.Id);
            Imagens(dados, botao, pastaIcones);
            return dados;
        }

        /// <summary>Dica e ícones: 16 px em Image; 128 px (ou 32) ajustado a 32 DIP em LargeImage; 128 px na dica.</summary>
        static void Imagens(ButtonData dados, BotaoDef botao, string pastaIcones)
        {
            if (!string.IsNullOrEmpty(botao.Dica)) dados.ToolTip = botao.Dica;
            var pequeno = Icone(pastaIcones, botao.Icone, 16);
            if (pequeno != null) dados.Image = pequeno;
            var ilustracao = Icone(pastaIcones, botao.Icone, 128);
            var grande = IconeGrande((BitmapSource)(ilustracao ?? Icone(pastaIcones, botao.Icone, 32)));
            if (grande != null) dados.LargeImage = grande;
            if (ilustracao != null)
            {
                dados.LongDescription = botao.Dica;
                dados.ToolTipImage = ilustracao;
            }
        }

        static BitmapSource IconeGrande(BitmapSource imagem)
        {
            if (imagem == null) return null;
            // Só a escala lógica muda: 128 pixels a 384 DPI ocupam 32 DIP, sem recortar ou reamostrar a arte.
            int stride = (imagem.PixelWidth * imagem.Format.BitsPerPixel + 7) / 8;
            var pixels = new byte[stride * imagem.PixelHeight];
            imagem.CopyPixels(pixels, stride, 0);
            double dpi = Math.Max(imagem.PixelWidth, imagem.PixelHeight) * 96.0 / 32;
            var ajustada = BitmapSource.Create(imagem.PixelWidth, imagem.PixelHeight, dpi, dpi,
                imagem.Format, imagem.Palette, pixels, stride);
            ajustada.Freeze();
            return ajustada;
        }

        /// <summary>
        /// Icons\&lt;nome&gt;_&lt;tamanho&gt;.png lido por inteiro na hora (OnLoad): o arquivo não fica travado e a
        /// pasta da versão pode ser substituída com o Revit aberto. Ausente ou ilegível: null e linha no log.
        /// </summary>
        public static ImageSource Icone(string pastaIcones, string nome, int tamanho)
        {
            if (string.IsNullOrEmpty(pastaIcones) || string.IsNullOrEmpty(nome)) return null;
            var caminho = Path.Combine(pastaIcones, nome + "_" + tamanho + ".png");
            if (!File.Exists(caminho))
            {
                RegistroLoader.Erro("Ícone ausente: " + caminho);
                return null;
            }
            try
            {
                var imagem = new BitmapImage();
                imagem.BeginInit();
                imagem.CacheOption = BitmapCacheOption.OnLoad;
                imagem.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                imagem.UriSource = new Uri(caminho, UriKind.Absolute);
                imagem.EndInit();
                imagem.Freeze();
                return imagem;
            }
            catch (Exception ex)
            {
                RegistroLoader.Erro("Ícone ilegível: " + caminho, ex);
                return null;
            }
        }
    }
}
