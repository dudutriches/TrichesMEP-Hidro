using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Loader;

// Compilar com IconesDeModelagem.cs. Ensaio e atualização da aba na sessão já aberta, sem transação no RVT.
public static class TaskCommand
{
    public static string Run(UIApplication app, string root)
    {
        const string prefixo = "TrichesMEPHidro_";
        var botoes = app.GetRibbonPanels("TrichesMEP Hidro").SelectMany(p => p.GetItems()).OfType<RibbonButton>()
            .Where(b => b.Name.StartsWith(prefixo, StringComparison.Ordinal)).ToDictionary(b => b.Name.Substring(prefixo.Length));
        string[] esperados = { "TracarRamal", "Ventilacao", "FerramentasMep", "CriarJuncoes", "EstudosPreliminares", "AnalisarShafts",
            "OneClickModelling" };
        if (!esperados.All(botoes.ContainsKey)) throw new InvalidOperationException("Faltam botões esperados na aba Hidro.");
        var originais = botoes.ToDictionary(par => par.Key, par => par.Value.LargeImage);
        var antes = botoes.ToDictionary(par => par.Key, par => new Estado(par.Value));
        var novas = new Dictionary<string, BitmapSource>();
        foreach (var par in botoes.Where(p => IconesDeModelagem.EhAlvo(p.Key)))
        {
            // A dica conserva a arte-matriz, inclusive depois de várias aplicações na mesma sessão.
            var matriz = par.Value.ToolTipImage as BitmapSource;
            if (matriz == null) throw new InvalidOperationException("Arte original indisponível: " + par.Key);
            novas.Add(par.Key, IconesDeModelagem.Enquadrar(par.Key, matriz, Math.Max(originais[par.Key].Width, originais[par.Key].Height)));
        }
        var recibo = new List<object>();
        try
        {
            foreach (var par in novas) botoes[par.Key].LargeImage = par.Value;
            foreach (var par in botoes)
            {
                var anterior = antes[par.Key];
                var atual = new Estado(par.Value);
                bool alvo = novas.ContainsKey(par.Key);
                if (atual.Texto != anterior.Texto || atual.TextoDica != anterior.TextoDica || atual.Dica.Hash != anterior.Dica.Hash ||
                    atual.Pequena.Hash != anterior.Pequena.Hash || atual.Grande.LarguraDip != anterior.Grande.LarguraDip ||
                    atual.Grande.AlturaDip != anterior.Grande.AlturaDip || (!alvo && atual.Grande.Hash != anterior.Grande.Hash))
                    throw new InvalidOperationException("A faixa divergiu das dimensões ou da apresentação inicial de " + par.Key);
                double escala = par.Key == "FerramentasMep" || par.Key == "CriarJuncoes" ? 0.99 : 0.90;
                if (alvo && (Math.Abs(atual.Grande.LarguraVisivelPx - escala * anterior.Dica.LarguraVisivelPx) > 2 ||
                    Math.Abs(atual.Grande.AlturaVisivelPx - escala * anterior.Dica.AlturaVisivelPx) > 2 ||
                    atual.Grande.Hash != new Medida(novas[par.Key]).Hash))
                    throw new InvalidOperationException("Escala inesperada na imagem do botão " + par.Key);
                recibo.Add(new { id = par.Key, alvo = alvo, escalaLinear = alvo ? escala : 1.0, antes = anterior, depois = atual });
            }
        }
        catch
        {
            foreach (var id in novas.Keys) botoes[id].LargeImage = originais[id];
            throw;
        }
        return new JavaScriptSerializer().Serialize(new { botoes = recibo });
    }

    public sealed class Estado
    {
        public string Texto, TextoDica;
        public Medida Grande, Pequena, Dica;
        internal Estado(RibbonButton botao)
        {
            Texto = botao.ItemText;
            TextoDica = botao.ToolTip;
            Grande = new Medida((BitmapSource)botao.LargeImage);
            Pequena = new Medida((BitmapSource)botao.Image);
            Dica = new Medida((BitmapSource)botao.ToolTipImage);
        }
    }

    public sealed class Medida
    {
        public double LarguraDip, AlturaDip;
        public int LarguraVisivelPx, AlturaVisivelPx;
        public string Hash;
        internal Medida(BitmapSource imagem)
        {
            if (imagem == null) return;
            LarguraDip = imagem.Width;
            AlturaDip = imagem.Height;
            int w = imagem.PixelWidth, h = imagem.PixelHeight;
            var pixels = new byte[w * h * 4];
            new FormatConvertedBitmap(imagem, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, w * 4, 0);
            using (var sha = SHA256.Create()) Hash = BitConverter.ToString(sha.ComputeHash(pixels)).Replace("-", "");
            int minX = w, maxX = -1, minY = h, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (pixels[(y * w + x) * 4 + 3] >= 128)
                    {
                        minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                        minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                    }
            LarguraVisivelPx = Math.Max(0, maxX - minX + 1);
            AlturaVisivelPx = Math.Max(0, maxY - minY + 1);
        }
    }
}
