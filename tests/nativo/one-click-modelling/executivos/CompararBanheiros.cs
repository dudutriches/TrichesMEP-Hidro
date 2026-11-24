using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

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

public static class CompararBanheiros
{
    static double Distancia(Ponto a, Ponto b)
    {
        return Math.Sqrt(Math.Pow(a.X-b.X,2) + Math.Pow(a.Y-b.Y,2) + Math.Pow(a.Z-b.Z,2));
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
#if DESTINO_REAL
        if (fixarDestino)
            contexto.Destinos = new[] { new DestinoSanitario(caso.destino.id, caso.destino.entidadePorta,
                TipoTrechoSanitario.Esgoto, caso.destino.Ponto, caso.destino.Direcao, caso.destino.dn) };
#else
        if (fixarDestino) throw new InvalidOperationException("A revisão comparada não fornece ligação a destino fixo.");
#endif
        try
        {
            var opcoes = GeradorImplantacoes.Gerar(pecas, contexto).Select(op =>
            {
                var topologia = TopologiaConexoesSanitarias.Analisar(op.Rede.Trechos);
                var ramal = op.Rede.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == caixa.Id).ToList();
                int joelhos = topologia.Nos.Count(n => n.Tipo == TipoConexaoSanitaria.Joelho &&
                    n.Portas.Count(p => ramal.Contains(topologia.Segmentos[p.IndiceSegmento].Trecho)) == 2);
                var esgoto = op.Rede.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto).ToArray();
                var pontas = esgoto.Where(t => !esgoto.Any(s => Distancia(t.FimMm, s.InicioMm) < .01)).ToList();
                if (pontas.Count == 0) throw new InvalidDataException("A alternativa não contém extremo a jusante.");
                double afastamento = pontas.Min(t => Distancia(t.FimMm, caso.destino.Ponto));
                if (fixarDestino && (afastamento > .01 || pontas.Count != 1))
                    throw new InvalidDataException("O eixo não termina exclusivamente na boca executiva.");
                return new { op.Nome, joelhosCaixa = joelhos,
                    eixoCaixaMm = ramal.Sum(t => Distancia(t.InicioMm,t.FimMm)), distanciaDestinoMm = afastamento };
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
