using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Na análise do pavimento inteiro, as mesmas células atendem a várias origens. O cache termina com o nível.
    internal sealed class GradesDaTransicao
    {
        private readonly PavimentoLido _piso;
        private readonly IReadOnlyList<RegiaoEmPlanta> _semTubo;
        private readonly double _curva;
        private readonly ConcurrentDictionary<(double, double), Lazy<GradeDeRotas>> _grades = new();
        private readonly Lazy<AlturasDoPavimento> _alturas;
        private readonly Dictionary<(GradeDeRotas, Ponto, double), BuscaDeRotas> _buscas = new();
        private long _disponivel = 96L * 1024 * 1024;

        internal GradesDaTransicao(CaminhoDaDescida caminho, AlturasInformadas informadas, double curva)
        {
            _piso = caminho.Analisado.Pavimento;
            _semTubo = caminho.AreasSemTubo;
            _curva = curva;
            _alturas = new Lazy<AlturasDoPavimento>(() => new AlturasDoPavimento(_piso, informadas));
        }

        internal AlturasDoPavimento Alturas => _alturas.Value;

        // A busca até cada célula é a mesma no par e na origem isolada. A entrada no shaft é verificada de novo.
        internal BuscaDeRotas Buscar(GradeDeRotas grade, PrumadaDeEntrada prumada, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            var chave = (grade, prumada.Ponto, prumada.DeclividadePercentual);
            lock (_buscas)
                if (_buscas.TryGetValue(chave, out var anterior)) return anterior;
            var busca = BuscaDeRotas.DaPrumada(grade, prumada.Ponto, prumada.DeclividadePercentual, cancelar);
            // Grades recortadas são exclusivas do grupo e devem ser liberadas assim que ele terminar.
            if (_grades.Values.Any(g => g.IsValueCreated && g.Value == grade))
            {
                lock (_buscas)
                    if (busca.BytesDosVetores <= _disponivel && !_buscas.ContainsKey(chave))
                    {
                        _buscas.Add(chave, busca);
                        _disponivel -= busca.BytesDosVetores;
                    }
            }
            return busca;
        }

        internal GradeDeRotas Obter(IReadOnlyList<Ponto> pontos, double diametro, double rebaixo)
        {
            // Uma origem distante pode recortar a grade de outra. Só reutiliza quando a cobertura inteira cabe no alcance.
            double alcance = GradeDeRotas.AlcanceDasPrumadasMm - PavimentoLido.ForroOuPisoProximoMm;
            bool inteira = _piso.CoberturaDoTeto.SelectMany(e => e.Regiao.Contorno).All(p =>
                Math.Abs(p.X - pontos[0].X) <= alcance && Math.Abs(p.Y - pontos[0].Y) <= alcance);
            GradeDeRotas Criar() => new GradeDeRotas(_piso, Alturas, _semTubo, pontos, diametro, _curva, rebaixo);
            return inteira ? _grades.GetOrAdd((diametro, rebaixo), _ => new Lazy<GradeDeRotas>(Criar)).Value : Criar();
        }
    }
}
