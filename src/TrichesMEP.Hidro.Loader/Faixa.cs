using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>Cria a aba, os painéis e os botões a partir de um FaixaDef.</summary>
    public static class Faixa
    {
        private const int TamanhoImagemGrande = 32;
        private const double TamanhoImagemMenuMep = 40 * IconesDeModelagem.AmpliacaoFerramentasMep;
        private const double TamanhoCotoveloVerticalMenu = 52 * IconesDeModelagem.AmpliacaoFerramentasMep;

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
                    double tamanho = TamanhoImagemNaLista(grupo[0].Id, item.Id);
                    lista.AddPushButton(Dados(item, caminhoLoader, pastaIcones, tamanho));
                }
                return;
            }
            var dados = grupo.Select(b => Dados(b, caminhoLoader, pastaIcones)).ToList();
            if (dados.Count == 1) painel.AddItem(dados[0]);
            else if (dados.Count == 2) painel.AddStackedItems(dados[0], dados[1]);
            else painel.AddStackedItems(dados[0], dados[1], dados[2]);
        }

        internal static double TamanhoImagemNaLista(string lista, string item)
        {
            if (!IconesDeModelagem.EhMenuDeModelagem(lista)) return TamanhoImagemGrande;
            return item == "CotoveloCima" || item == "CotoveloBaixo" ? TamanhoCotoveloVerticalMenu : TamanhoImagemMenuMep;
        }

        static PushButtonData Dados(BotaoDef botao, string caminhoLoader, string pastaIcones, double tamanhoGrande = TamanhoImagemGrande)
        {
            var dados = new PushButtonData("TrichesMEPHidro_" + botao.Id, botao.Texto, caminhoLoader, "TrichesMEP.Hidro.Loader.Cmd_" + botao.Id);
            if (botao.Id == "Tutorial") dados.AvailabilityClassName = typeof(DisponivelSempre).FullName;
            Imagens(dados, botao, pastaIcones, tamanhoGrande);
            return dados;
        }

        /// <summary>O popup usa a dimensão lógica de LargeImage. A dica e o ícone de acesso rápido mantêm os arquivos originais.</summary>
        static void Imagens(ButtonData dados, BotaoDef botao, string pastaIcones, double tamanhoGrande = TamanhoImagemGrande)
        {
            if (!string.IsNullOrEmpty(botao.Dica)) dados.ToolTip = botao.Dica;
            var pequeno = Icone(pastaIcones, botao.Icone, 16);
            if (pequeno != null) dados.Image = pequeno;
            var ilustracao = Icone(pastaIcones, botao.Icone, 128);
            var fonte = ilustracao ?? Icone(pastaIcones, botao.Icone, 32);
            if (fonte == null && tamanhoGrande > TamanhoImagemGrande) fonte = pequeno;
            var grande = tamanhoGrande == TamanhoCotoveloVerticalMenu
                ? EnquadrarCotoveloNoMenu((BitmapSource)fonte)
                : IconeGrande((BitmapSource)fonte, tamanhoGrande);
            if (grande != null) dados.LargeImage = IconesDeModelagem.EhAlvo(botao.Id)
                ? IconesDeModelagem.Enquadrar(botao.Id, grande, tamanhoGrande) : grande;
            if (ilustracao != null) dados.ToolTipImage = ilustracao;
        }

        // A boca dos dois cotovelos mantém a mesma origem horizontal. Só a posição vertical do desenho
        // muda no quadro: o tubo de saída pode ocupar a parte superior ou inferior da arte original.
        static BitmapSource EnquadrarCotoveloNoMenu(BitmapSource imagem)
        {
            if (imagem == null) return null;
            int largura = imagem.PixelWidth, altura = imagem.PixelHeight;
            if (largura != altura) return IconeGrande(imagem, TamanhoImagemMenuMep);
            var pixels = new int[largura * altura];
            new FormatConvertedBitmap(imagem, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, largura * 4, 0);
            int topo = altura, baseVisivel = -1;
            int margem = (int)Math.Round(largura * 15.0 / 128);
            for (int y = 0; y < altura; y++)
            {
                for (int x = 0; x < largura; x++)
                {
                    if (((uint)pixels[y * largura + x] >> 24) == 0) continue;
                    topo = Math.Min(topo, y);
                    baseVisivel = y;
                    margem = Math.Min(margem, Math.Min(x, largura - 1 - x));
                }
            }
            if (baseVisivel < topo) return IconeGrande(imagem, TamanhoImagemMenuMep);
            int lado = Math.Max(largura - 2 * margem, baseVisivel - topo + 1);
            int origemX = (largura - lado) / 2;
            int origemY = (int)Math.Floor((topo + baseVisivel + 1 - lado) / 2.0);
            var quadro = new int[lado * lado];
            for (int y = Math.Max(0, origemY); y < Math.Min(altura, origemY + lado); y++)
                Array.Copy(pixels, y * largura + origemX, quadro, (y - origemY) * lado, lado);

            // A arte de 128 px conserva a escala óptica de 57,2 DIP. Os PNGs menores e as artes que
            // chegam às bordas cabem na linha de 44 DIP sem cortar pixels nem alongar a peça.
            double dpi = lado * 96.0 / TamanhoImagemMenuMep;
            if (largura >= 128) dpi = Math.Max(dpi, largura * 96.0 / TamanhoCotoveloVerticalMenu);
            var resultado = BitmapSource.Create(lado, lado, dpi, dpi, PixelFormats.Bgra32, null, quadro, lado * 4);
            resultado.Freeze();
            return resultado;
        }

        static BitmapSource IconeGrande(BitmapSource imagem, double tamanhoDip)
        {
            if (imagem == null) return null;
            // Ajusta apenas a escala lógica. Todos os pixels e o canal alfa da arte são preservados.
            int stride = (imagem.PixelWidth * imagem.Format.BitsPerPixel + 7) / 8;
            var pixels = new byte[stride * imagem.PixelHeight];
            imagem.CopyPixels(pixels, stride, 0);
            double dpi = Math.Max(imagem.PixelWidth, imagem.PixelHeight) * 96.0 / tamanhoDip;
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
