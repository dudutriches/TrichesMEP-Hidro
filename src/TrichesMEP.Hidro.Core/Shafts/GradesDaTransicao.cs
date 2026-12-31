using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Na análise do pavimento inteiro, as mesmas células atendem a várias origens. As buscas terminam com o nível.
    internal sealed class GradesDaTransicao
    {
        private readonly PavimentoLido _piso;
        private readonly IReadOnlyList<RegiaoEmPlanta> _semTubo;
        private readonly double _curva;
        private readonly ConcurrentDictionary<(double, double), Lazy<GradeDeRotas>> _grades = new();
        private readonly Guardadas _anteriores;
        private readonly Lazy<AlturasDoPavimento> _alturas;
        private readonly Dictionary<(GradeDeRotas, Ponto, double), BuscaDeRotas> _buscas = new();
        private long _disponivel = 96L * 1024 * 1024;
        // As grades sem os tubos das outras origens, e onde eles passam. Nulas na busca que ainda não sabe quais são.
        private readonly GradesDaTransicao _livres;
        private readonly IReadOnlyList<RegiaoEmPlanta> _ocupado;
        private readonly ConcurrentDictionary<GradeDeRotas, Lazy<GradeDeRotas>> _ocupadas = new();

        internal GradesDaTransicao(CaminhoDaDescida caminho, Lazy<AlturasDoPavimento> alturas, double curva, Guardadas anteriores = null)
        {
            _piso = caminho.Analisado.Pavimento;
            _semTubo = ShaftExistente.SemTubo(caminho.AreasSemTubo, caminho.Existentes, Array.Empty<Ponto>());
            _curva = curva;
            _alturas = alturas;
            if (anteriores?.Servem(this) == true) _anteriores = anteriores;
        }

        // A repetição pode não pedir nenhuma grade. A busca de alternativas logo depois ainda precisa delas.
        // Só as grades inteiras do último andar, sem as buscas, os recortes ou as demais rodadas.
        internal Guardadas Guardar()
        {
            // Sem rebaixo e com o rebaixo máximo. Os vetores básicos somam até 19 bytes por célula, fora os índices.
            const int maximoDeCelulasPorGrade = 250000;
            if (_grades.IsEmpty) return _anteriores;
            if (_grades.Count > 2 || _grades.Values.Any(g => !g.IsValueCreated || g.Value.Celulas > maximoDeCelulasPorGrade)) return null;
            return new Guardadas(this);
        }

        internal sealed class Guardadas
        {
            private readonly PavimentoLido _piso;
            private readonly IReadOnlyList<RegiaoEmPlanta> _semTubo;
            private readonly double _curva;
            private readonly AlturasInformadas _alturas;
            internal readonly IReadOnlyDictionary<(double, double), GradeDeRotas> Inteiras;

            internal Guardadas(GradesDaTransicao andar)
            {
                _piso = andar._piso;
                _semTubo = andar._semTubo;
                _curva = andar._curva;
                _alturas = andar.Alturas.Informadas;
                Inteiras = andar._grades.ToDictionary(p => p.Key, p => p.Value.Value);
            }

            internal bool Servem(GradesDaTransicao andar)
            {
                if (_piso != andar._piso || _curva != andar._curva || !RegiaoEmPlanta.Iguais(_semTubo, andar._semTubo)) return false;
                var alturas = andar.Alturas.Informadas;
                return _alturas.PeDireitoMm == alturas.PeDireitoMm && _alturas.AlturaAteALajeMm == alturas.AlturaAteALajeMm &&
                    _alturas.PeDireitoEmTodoOPavimento == alturas.PeDireitoEmTodoOPavimento &&
                    _alturas.LajeEmTodoOPavimento == alturas.LajeEmTodoOPavimento;
            }
        }

        private GradesDaTransicao(GradesDaTransicao livres, IReadOnlyList<RegiaoEmPlanta> ocupado)
        {
            (_piso, _semTubo, _curva, _alturas) = (livres._piso, livres._semTubo, livres._curva, livres._alturas);
            (_livres, _ocupado) = (livres, livres._ocupado == null ? ocupado : livres._ocupado.Concat(ocupado).ToList());
        }

        /// <summary>As mesmas grades com estes lugares ocupados: o tubo passa em volta, com a folga de qualquer obstáculo.</summary>
        internal GradesDaTransicao EmVolta(IReadOnlyList<RegiaoEmPlanta> ocupado) => new GradesDaTransicao(this, ocupado);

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

        /// <param name="semTubo">As áreas do nível, menos os shafts aprovados por onde as prumadas do grupo descem.</param>
        internal GradeDeRotas Obter(IReadOnlyList<Ponto> pontos, double diametro, double rebaixo,
            IReadOnlyList<RegiaoEmPlanta> semTubo)
        {
            if (_livres != null)
                return _ocupadas.GetOrAdd(_livres.Obter(pontos, diametro, rebaixo, semTubo), livre => new Lazy<GradeDeRotas>(() =>
                    livre.ComOutrasAreas(_ocupado, new ObstaculosDoTubo(_piso, Alturas, semTubo.Concat(_ocupado).ToList(), diametro,
                        _curva, rebaixo)))).Value;
            // Uma origem distante pode recortar a grade de outra. Só reutiliza quando a cobertura inteira cabe no alcance.
            double alcance = GradeDeRotas.AlcanceDasPrumadasMm - PavimentoLido.ForroOuPisoProximoMm;
            bool inteira = _piso.CoberturaDoTeto.SelectMany(e => e.Regiao.Contorno).All(p =>
                Math.Abs(p.X - pontos[0].X) <= alcance && Math.Abs(p.Y - pontos[0].Y) <= alcance);
            GradeDeRotas Criar(IReadOnlyList<RegiaoEmPlanta> areas) =>
                new GradeDeRotas(_piso, Alturas, areas, pontos, diametro, _curva, rebaixo);
            if (!inteira) return Criar(semTubo);
            var doNivel = _grades.GetOrAdd((diametro, rebaixo), chave => new Lazy<GradeDeRotas>(() =>
                _anteriores != null && _anteriores.Inteiras.TryGetValue(chave, out var pronta) ? pronta : Criar(_semTubo))).Value;
            if (semTubo.Count == _semTubo.Count) return doNivel;
            return doNivel.ComOutrasAreas(_semTubo.Where(a => !semTubo.Any(b => a.Contorno.SequenceEqual(b.Contorno))),
                new ObstaculosDoTubo(_piso, Alturas, semTubo, diametro, _curva, rebaixo));
        }
    }
}
