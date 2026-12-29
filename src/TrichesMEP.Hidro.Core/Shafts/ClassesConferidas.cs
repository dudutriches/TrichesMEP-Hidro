using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>A classe de cada lugar com cada desvio. Uma conferência por traçado: trocar a seleção só consulta.</summary>
    internal sealed class ClassesConferidas
    {
        private readonly bool _conferido;
        private readonly RodadaDeTransicoes _rodada;
        private readonly double? _peDireito;
        private readonly Dictionary<(LugarNoTipo, OpcaoDeTransicao), ClassificacaoDeShaft> _classes;
        private readonly Dictionary<OpcaoDeTransicao, string> _notas;

        /// <param name="conferido">Falso com pendências na leitura do pavimento analisado.</param>
        internal ClassesConferidas(bool conferido, RodadaDeTransicoes rodada, double? peDireito)
        {
            _conferido = conferido; _rodada = rodada; _peDireito = peDireito;
            _classes = new(); _notas = new();
        }

        /// <summary>Parte das que já foram conferidas, sem mexer nelas.</summary>
        internal ClassesConferidas(ClassesConferidas anteriores) : this(anteriores._conferido, anteriores._rodada, anteriores._peDireito)
        {
            _classes = new(anteriores._classes);
            _notas = new(anteriores._notas);
        }

        internal ClassificacaoDeShaft this[LocalAnalisado linha, OpcaoDeTransicao opcao] => _classes[(linha.Lugar, opcao)];

        /// <summary>As lajes, as paredes e as peças a conferir no traçado. Vazia sem nenhuma.</summary>
        internal string Nota(OpcaoDeTransicao opcao) => _notas[opcao];

        /// <summary>As do andar do desvio.</summary>
        internal AlturasDoPavimento Alturas(OpcaoDeTransicao opcao) => _rodada.Alturas(opcao, _peDireito);

        internal CompatibilidadeDaTransicao Conferir(OpcaoDeTransicao opcao, MontagemDoDesvio montagem)
        {
            var compatibilidade = new CompatibilidadeDaTransicao(opcao);
            var alturas = Alturas(opcao);
            string nota = compatibilidade.Descrever(alturas);
            _notas[opcao] = nota.Length == 0 ? "" : AlteracaoDeShafts.Nomes(opcao) + " · " + nota;
            foreach (var origem in opcao.Origens)
                _classes[(origem.Lugar, opcao)] = new ClassificacaoDeShaft(origem.Lugar.Nome,
                    compatibilidade.Fatos(origem, _conferido, montagem, alturas, _rodada.Continuacao(opcao, origem)), nota);
            return compatibilidade;
        }

        /// <summary>A proposta entrou no modelo como estava, e falta nela o mesmo que faltava. Sem uma igual, a reserva é conferida como as
        /// do modelo.</summary>
        internal void Passar(OpcaoDeTransicao proposta, OpcaoDeTransicao inserida)
        {
            if (proposta == null) { Conferir(inserida, MontagemDoDesvio.Pendente); return; }
            _notas[inserida] = _notas[proposta];
            foreach (var origem in proposta.Origens) _classes[(origem.Lugar, inserida)] = this[origem, proposta];
        }

        /// <summary>A descida sem desvio: a que chega reta e a que não tem saída.</summary>
        internal void Conferir(LocalAnalisado linha, string causa = "") => _classes[(linha.Lugar, null)] =
            new ClassificacaoDeShaft(linha.Lugar.Nome, FatosDoLugar.SemTransicao(linha, _conferido, causa));

        internal void Comparar(LocalAnalisado linha, OpcaoDeTransicao opcao, string alternativa) =>
            _classes[(linha.Lugar, opcao)] = this[linha, opcao].ComAlternativa(alternativa);

        /// <summary>Com o que o conjunto dos desvios acrescenta a cada lugar.</summary>
        internal QuadroDeShafts Quadro(IEnumerable<LocalAnalisado> linhas, PlanoDeTransicoes plano) =>
            new QuadroDeShafts(linhas.Where(ClassificacaoDeShaft.Principal).Select(linha =>
            {
                var opcao = plano.Para(linha);
                var classe = this[linha, opcao];
                return (linha.Lugar, opcao == null ? classe : classe.Com(plano.Fatos(opcao).ToList()));
            }));
    }
}
