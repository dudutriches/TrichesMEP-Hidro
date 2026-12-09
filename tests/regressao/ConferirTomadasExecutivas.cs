using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

// Mede as tomadas de ventilação das opções dos banheiros executivos, sem depender da regra do Core:
// distância ao longo do ramal da boca ao nó do tê, joelhos antes dele e folgas até os vértices vizinhos.
// Uso: ConferirTomadasExecutivas.exe <casos.json> fixo|livre
public class BocaExecutiva
{
    public int id { get; set; }
    public int entidadePorta { get; set; }
    public double[] p { get; set; }
    public double[] d { get; set; }
    public double dn { get; set; }
    public Ponto Ponto { get { return new Ponto(p[0], p[1], p[2]); } }
    public Ponto Direcao { get { return new Ponto(d[0], d[1], d[2]); } }
}

public class BanheiroExecutivo
{
    public string chave { get; set; }
    public BocaExecutiva caixa { get; set; }
    public BocaExecutiva bacia { get; set; }
    public BocaExecutiva destino { get; set; }
}

public static class ConferirTomadasExecutivas
{
    static readonly Dictionary<int, int> Tabela1 = new Dictionary<int, int> { { 40, 1000 }, { 50, 1200 }, { 75, 1800 }, { 100, 2400 } };
    static double D(Ponto a, Ponto b) { return Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2)); }
    static bool Perto(Ponto a, Ponto b) { return D(a, b) <= 1e-3; }
    static double R(double x) { return Math.Round(x, 2); }

    static bool Dobra(TrechoSanitario a, TrechoSanitario b)
    {
        double la = D(a.InicioMm, a.FimMm), lb = D(b.InicioMm, b.FimMm);
        double cos = ((a.FimMm.X - a.InicioMm.X) * (b.FimMm.X - b.InicioMm.X) + (a.FimMm.Y - a.InicioMm.Y) * (b.FimMm.Y - b.InicioMm.Y) +
            (a.FimMm.Z - a.InicioMm.Z) * (b.FimMm.Z - b.InicioMm.Z)) / (la * lb);
        return cos < Math.Cos(Math.PI / 180);
    }

    static object Tomada(IReadOnlyList<TrechoRetratado> trechos, PecaSanitaria peca)
    {
        var ramal = trechos.Where(t => t.Trecho.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaDona == peca.Id).Select(t => t.Trecho).ToList();
        var ar = trechos.Where(t => t.Trecho.Tipo == TipoTrechoSanitario.Ventilacao && t.PecaDona == peca.Id).Select(t => t.Trecho).ToList();
        var tomadas = ar.Where(v => !ar.Any(o => Perto(o.FimMm, v.InicioMm))).ToList();
        var cadeia = new List<TrechoSanitario>();
        var atual = ramal.FirstOrDefault(t => Perto(t.InicioMm, peca.SaidaMm));
        while (atual != null && !cadeia.Contains(atual))
        {
            cadeia.Add(atual);
            var fim = atual.FimMm;
            atual = ramal.FirstOrDefault(t => Perto(t.InicioMm, fim));
        }
        if (tomadas.Count != 1 || cadeia.Count == 0) return new { erro = "tomadas=" + tomadas.Count + " trechos=" + cadeia.Count };
        var no = tomadas[0].InicioMm;
        int k = cadeia.FindIndex(t => Perto(t.FimMm, no));
        if (k < 0) return new { erro = "tomada fora do ramal da peça" };
        double aoLongo = cadeia.Take(k + 1).Sum(t => D(t.InicioMm, t.FimMm));
        int joelhos = Enumerable.Range(1, k).Count(i => Dobra(cadeia[i - 1], cadeia[i]));
        int ultimoVertice = Enumerable.Range(1, k).Where(i => Dobra(cadeia[i - 1], cadeia[i])).DefaultIfEmpty(0).Max();
        double doVertice = cadeia.Skip(ultimoVertice).Take(k + 1 - ultimoVertice).Sum(t => D(t.InicioMm, t.FimMm));
        double ateProximo = 0;
        for (int i = k + 1; i < cadeia.Count; i++)
        {
            ateProximo += D(cadeia[i].InicioMm, cadeia[i].FimMm);
            if (i + 1 < cadeia.Count && Dobra(cadeia[i], cadeia[i + 1])) break;
        }
        // Rumo horizontal da espera em relação ao trecho que chega ao tê: 0 quando sai perpendicular a ele.
        var chega = cadeia[k];
        var sai = tomadas[0];
        double hx = chega.FimMm.X - chega.InicioMm.X, hy = chega.FimMm.Y - chega.InicioMm.Y;
        double vx = sai.FimMm.X - sai.InicioMm.X, vy = sai.FimMm.Y - sai.InicioMm.Y;
        double cosEspera = Math.Abs(hx * vx + hy * vy) / Math.Max(1e-9, Math.Sqrt(hx * hx + hy * hy) * Math.Sqrt(vx * vx + vy * vy));
        int dn = (int)Math.Round(cadeia[0].DnMm);
        bool regra = Tabela1.ContainsKey(dn) && aoLongo >= 2 * dn - 1e-6 && aoLongo <= Tabela1[dn] + 1e-6;
        return new { dn, aoLongoMm = R(aoLongo), joelhosAntes = joelhos, doVerticeMm = R(doVertice), ateProximoMm = R(ateProximo),
            cosEsperaTrecho = Math.Round(cosEspera, 4), regra };
    }

    static object Comparar(BanheiroExecutivo caso, bool fixarDestino)
    {
        var caixa = new PecaSanitaria(caso.caixa.id, TipoPecaSanitaria.CaixaSifonada, caso.caixa.Ponto, caso.caixa.dn)
            { DirecaoSaida = caso.caixa.Direcao, GiroDeCaixaBloqueado = true };
        var bacia = new PecaSanitaria(caso.bacia.id, TipoPecaSanitaria.Bacia, caso.bacia.Ponto, caso.bacia.dn)
            { DirecaoSaida = caso.bacia.Direcao };
        var pecas = new[] { caixa, bacia };
        var contexto = new ContextoImplantacao
        {
            Geometrias = pecas.Select(p => new GeometriaPecaImplantacao(p.Id, p.Tipo, p.SaidaMm) { Fixa = true }).ToList()
        };
        if (fixarDestino)
            contexto.Destinos = new[] { new DestinoSanitario(caso.destino.id, caso.destino.entidadePorta,
                TipoTrechoSanitario.Esgoto, caso.destino.Ponto, caso.destino.Direcao, caso.destino.dn) };
        try
        {
            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto).Select(op =>
            {
                var retrato = new RetratoAlternativaSanitaria(op.Rede, op.Pecas);
                return new
                {
                    op.Nome,
                    deficitBolsasMm = R(retrato.DeficitBolsasMm),
                    conferirTomadas = retrato.ConferenciaDasTomadas,
                    caixa = Tomada(retrato.Trechos, caixa),
                    bacia = Tomada(retrato.Trechos, bacia)
                };
            }).ToArray();
            return new { caso.chave, fixarDestino, opcoes };
        }
        catch (ArgumentException e)
        {
            return new { caso.chave, fixarDestino, recusa = e.Message };
        }
    }

    public static void Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.OutputEncoding = new UTF8Encoding(false);
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        foreach (var caso in json.Deserialize<BanheiroExecutivo[]>(File.ReadAllText(args[0], Encoding.UTF8)))
            Console.WriteLine(json.Serialize(Comparar(caso, args[1] == "fixo")));
    }
}
