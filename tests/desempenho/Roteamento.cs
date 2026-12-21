using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Web.Script.Serialization;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

// Mesmo csc do .NET Framework (C# 5) usado pelas redes de tests/regressao.
internal static class Roteamento
{
    public static int Main(string[] args)
    {
        try
        {
            int repeticoes = int.Parse(args[0]);
            int aquecimento = int.Parse(args[1]);
            var bateria = new[] { Caixa(1, 0), Bacia(2, 400, 500), Bacia(3, 500, 1900), Caixa(4, 2400) };
            var par = new[] { Caixa(1, 0), Bacia(2, 400, 500) };
            var destino = new DestinoSanitario(5, 0, TipoTrechoSanitario.Esgoto,
                new Ponto(1250, 0, -16), new Ponto(-.99995, 0, .0099995), 100);
            var resultados = new
            {
                livre = Medir(bateria, null, repeticoes, aquecimento),
                coletor = Medir(par, new[] { destino }, repeticoes, aquecimento)
            };
            Console.WriteLine(new JavaScriptSerializer().Serialize(resultados));
            return 0;
        }
        catch (Exception erro)
        {
            Console.Error.WriteLine(erro.Message);
            return 1;
        }
    }

    private static PecaSanitaria Bacia(int id, double x, double y)
    {
        return new PecaSanitaria(id, TipoPecaSanitaria.Bacia, new Ponto(x, y, 350), 100)
        { DirecaoSaida = new Ponto(0, 0, -1) };
    }

    private static PecaSanitaria Caixa(int id, double y)
    {
        return new PecaSanitaria(id, TipoPecaSanitaria.CaixaSifonada, new Ponto(0, y, 0), 50)
        { DirecaoSaida = new Ponto(1, 0, 0) };
    }

    private static object Medir(PecaSanitaria[] pecas, DestinoSanitario[] destinos, int repeticoes, int aquecimento)
    {
        var amostras = new double[repeticoes];
        int alternativas = 0, trechos = 0;
        var tempo = new Stopwatch();
        for (int i = -aquecimento; i < repeticoes; i++)
        {
            tempo.Restart();
            var rotas = PlanejadorSanitario.Gerar(pecas, destinos);
            tempo.Stop();
            if (i >= 0) amostras[i] = tempo.Elapsed.TotalMilliseconds;

            Conferir(rotas, pecas, destinos);
            int total = rotas.Sum(r => r.Trechos.Count);
            if (i > -aquecimento && (rotas.Count != alternativas || total != trechos))
                throw new InvalidOperationException("Carga de trabalho mudou entre chamadas do mesmo caso.");
            alternativas = rotas.Count;
            trechos = total;
        }
        return new { amostras, alternativas, trechos };
    }

    private static void Conferir(IReadOnlyList<AlternativaSanitaria> rotas, PecaSanitaria[] pecas,
        DestinoSanitario[] destinos)
    {
        if (rotas.Count == 0) throw new InvalidOperationException("Nenhuma rota gerada.");
        foreach (var rota in rotas)
        {
            var esgoto = rota.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto).ToArray();
            if (pecas.Any(p => !esgoto.Any(t => t.PecaId == p.Id && !t.InicioMm.Equals(t.FimMm))))
                throw new InvalidOperationException("Rota sem ramal de esgoto para alguma das peças.");
            if (destinos != null && !esgoto.Any(t => t.FimMm.Equals(destinos[0].PontoMm)))
                throw new InvalidOperationException("Rota sem chegada ao coletor.");
        }
    }
}
