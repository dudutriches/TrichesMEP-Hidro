using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

// Roda as mesmas geometrias em Cores diferentes e mede, em cada opcao, a folga de tubo entre as pecas do ramal da caixa.
// Pecas UnMEP SN: medidas do inventario de um projeto executivo e da montagem de 02/12/2026. So Core, sem Revit.
// Comparar.exe amostras <semente> <n> <fundo> <dnCaixa>  |  Comparar.exe lista <arquivo> <dnCaixa>
// Lista: por linha, "origem;grausCaixa;bx;by;bz;dx;dy;dz;grausDestino".
// Saida por geometria: id TAB COM/SEM TAB opcao|opcao|...  Opcao: nome;curvas;comprimento;folgaMin;trechoMin;livre;virada
public static class Comparar
{
    static readonly CultureInfo I = CultureInfo.InvariantCulture;
    static string N(double x) { return Math.Round(x, 2).ToString("0.##", I); }
    static double Dist(Ponto a, Ponto b) { return Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2)); }
    static double H(Ponto a, Ponto b) { return Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2)); }

    static double Joelho(int dn, bool noventa)
    {
        if (noventa) return dn == 40 ? 23.38 : dn == 50 ? 30.83 : dn == 75 ? 44.7 : 58.48; // DN 75 a 90 interpolado
        return dn == 40 ? 11.5 : dn == 50 ? 15.97 : dn == 75 ? 21.5 : 28.54;
    }
    static double PortaLateral(int dn) { return dn == 40 ? 150.15 : dn <= 50 ? 98.85 : dn == 75 ? 109.35 : 127.35; } // juncao 100 x dn a 45 graus

    static string Opcao(RetratoAlternativaSanitaria o, PecaSanitaria caixa, int dn)
    {
        var esgoto = o.Trechos.Where(t => t.Trecho.Tipo == TipoTrechoSanitario.Esgoto).ToList();
        int curvas = o.Nos.Count(n => n.Tipo == TipoConexaoSanitaria.Joelho);
        double comprimento = esgoto.Sum(t => Dist(t.Trecho.InicioMm, t.Trecho.FimMm));
        var tes = o.Trechos.Where(t => t.Trecho.Tipo == TipoTrechoSanitario.Ventilacao).Select(t => t.Trecho.InicioMm).ToList();
        var resto = esgoto.Where(t => t.PecaDona == caixa.Id && Dist(t.Trecho.InicioMm, t.Trecho.FimMm) > 0.01).Select(t => t.Trecho).ToList();
        var cadeia = new List<TrechoSanitario>();
        var atual = caixa.SaidaMm;
        while (true)
        {
            var p = resto.FirstOrDefault(t => Dist(t.InicioMm, atual) < 0.01);
            if (p == null) break;
            resto.Remove(p); cadeia.Add(p); atual = p.FimMm;
        }
        string cabeca = o.Nome.Replace(";", ",").Replace("|", "/") + ";" + curvas + ";" + N(comprimento);
        if (cadeia.Count == 0) return cabeca + ";sem-cadeia;;;";
        Func<TrechoSanitario, double[]> Dir = t => { double l = Dist(t.InicioMm, t.FimMm); return new[] { (t.FimMm.X - t.InicioMm.X) / l, (t.FimMm.Y - t.InicioMm.Y) / l, (t.FimMm.Z - t.InicioMm.Z) / l }; };
        Func<TrechoSanitario, TrechoSanitario, double> Virada = (a, b) => { var p = Dir(a); var q = Dir(b); return Math.Acos(Math.Max(-1, Math.Min(1, p[0] * q[0] + p[1] * q[1] + p[2] * q[2]))) * 180 / Math.PI; };
        // Nos do ramal: boca da caixa (0), te (T), joelho (4/9), reducao (R) e porta lateral da juncao (J).
        double folgaMin = double.MaxValue, acumulado = 0, pecaAntes = 0, livre = -1, virada = -1; string antes = "boca", trechoMin = "";
        for (int i = 0; i < cadeia.Count; i++)
        {
            acumulado += Dist(cadeia[i].InicioMm, cadeia[i].FimMm);
            string no; double peca;
            if (i == cadeia.Count - 1)
            {
                if ((int)Math.Round(cadeia[i].DnMm) != dn) { no = "emlinha"; peca = 0; }
                else { no = "juncao"; peca = PortaLateral(dn); }
            }
            else
            {
                double v = Virada(cadeia[i], cadeia[i + 1]);
                bool te = tes.Any(t => Dist(t, cadeia[i].FimMm) < 0.01);
                bool reducao = Math.Round(cadeia[i].DnMm) != Math.Round(cadeia[i + 1].DnMm);
                if (te) { no = "te"; peca = 21.2; }
                else if (reducao) { no = "reducao"; peca = 0; }
                else if (v >= 3) { no = v < 60 ? "j45" : "j90"; peca = Joelho(dn, v >= 60); }
                else continue; // emenda reta: nao ha peca
                if (no != "te" && no != "reducao") virada = v;
            }
            double folga = acumulado - pecaAntes - peca;
            if (no != "emlinha" && no != "reducao" && antes != "reducao" && folga < folgaMin) { folgaMin = folga; trechoMin = antes + "-" + no + "=" + N(acumulado); }
            if (i == cadeia.Count - 1) livre = acumulado;
            acumulado = 0; pecaAntes = peca; antes = no;
        }
        return cabeca + ";" + N(folgaMin) + ";" + trechoMin + ";" + N(livre) + ";" + antesDaJuncao(cadeia, Virada, tes);
    }

    // Virada do ultimo joelho antes da juncao (-1 se o ramal e reto) e o que vem por ultimo (te ou joelho).
    static string antesDaJuncao(List<TrechoSanitario> c, Func<TrechoSanitario, TrechoSanitario, double> virada, List<Ponto> tes)
    {
        for (int i = c.Count - 2; i >= 0; i--)
        {
            if (tes.Any(t => Dist(t, c[i].FimMm) < 0.01)) return "te";
            double v = virada(c[i], c[i + 1]);
            if (v >= 3) return N(v);
        }
        return "reto";
    }

    static string Rodar(double grausCaixa, double bx, double by, double bz, double dx, double dy, double dz, double grausDestino, int dn)
    {
        double ac = grausCaixa * Math.PI / 180, ad = grausDestino * Math.PI / 180;
        var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, 0, 0), dn) { DirecaoSaida = new Ponto(Math.Cos(ac), Math.Sin(ac), 0) };
        var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(bx, by, bz), 100) { DirecaoSaida = new Ponto(0, 0, -1) };
        var destino = new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, new Ponto(dx, dy, dz),
            new Ponto(Math.Cos(ad) * .99995, Math.Sin(ad) * .99995, .0099995), 100);
        try
        {
            var pecas = new[] { caixa, bacia };
            var op = PlanejadorSanitario.Gerar(pecas, new[] { destino }).ToList();
            return "COM\t" + string.Join("|", op.Select(o => Opcao(new RetratoAlternativaSanitaria(o, pecas), caixa, dn)));
        }
        catch (ArgumentException) { return "SEM\t"; }
    }

    public static void Main(string[] args)
    {
        CultureInfo.CurrentCulture = I;
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args[0] == "lista")
        {
            int dnl = int.Parse(args[2]);
            foreach (var linha in File.ReadAllLines(args[1]).Where(l => l.Trim().Length > 0))
            {
                var c = linha.Split(';');
                var v = c.Skip(1).Select(x => double.Parse(x, I)).ToArray();
                Console.WriteLine(c[0] + "\t" + Rodar(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], dnl));
            }
            return;
        }
        var r = new Random(int.Parse(args[1]));
        int n = int.Parse(args[2]); double fundo = double.Parse(args[3], I); int dn = int.Parse(args[4]);
        for (int k = 1; k <= n; k++)
        {
            // A sequencia de sorteio e a mesma do Causa.cs: as geometrias so se repetem com a mesma ordem.
            int gc = r.Next(8) * 45, gd = r.Next(8) * 45;
            double bx = Math.Round(-900 + r.NextDouble() * 1800, 3), by = Math.Round(-900 + r.NextDouble() * 1800, 3), bz = Math.Round(300 + r.NextDouble() * 150, 3);
            double dx = Math.Round(-1600 + r.NextDouble() * 3200, 3), dy = Math.Round(-1600 + r.NextDouble() * 3200, 3), dz = Math.Round(-20 - r.NextDouble() * fundo, 3);
            string id = string.Join(" ", new double[] { gc, bx, by, bz, dx, dy, dz, gd }.Select(x => x.ToString("0.###", I)));
            Console.WriteLine(id + "\t" + Rodar(gc, bx, by, bz, dx, dy, dz, gd, dn));
        }
    }
}
