using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a planta de um pavimento mostra da linha escolhida: a prumada onde ela está naquele andar. Ela desce no shaft do
    /// tipo até o andar do desvio do plano. Nele aparecem os dois shafts e a rota entre eles. Dali para baixo, só o novo.</summary>
    public sealed class PrumadaNaPlanta
    {
        private PrumadaNaPlanta(LocalAnalisado linha, List<LocalDeShaft> shafts, LocalDeShaft proposta, List<Rota> trecho1, Rota trecho2,
            List<TuboDaDescida> tubos, IEnumerable<TuboNoCaminho> noCaminho)
        {
            Linha = linha; Shafts = shafts.AsReadOnly(); Proposta = proposta; Trecho1 = trecho1.AsReadOnly(); Trecho2 = trecho2;
            Tubos = tubos.AsReadOnly();
            Atingidos = noCaminho.Select(t => t.Tubo).ToList().AsReadOnly();
            // O atingido na partida vem da prumada, e não da descida: o que une os dois é o lugar.
            Preenchidos = tubos.Where(tubo => tubo.Rede != RedeDaPrumada.Ventilacao && !Atingidos.Any(a => a.Rede == tubo.Rede &&
                Medida.Horizontal(a.Centro, tubo.Centro) < Medida.Epsilon)).ToList().AsReadOnly();
        }

        public LocalAnalisado Linha { get; }
        /// <summary>O da linha e o do desvio que já está no modelo.</summary>
        public IReadOnlyList<LocalDeShaft> Shafts { get; }
        /// <summary>A reserva que o plano propõe e que ainda não foi inserida. Nula quando este pavimento não tem nenhuma.</summary>
        public LocalDeShaft Proposta { get; }
        public IReadOnlyList<Rota> Trecho1 { get; }
        public Rota Trecho2 { get; }
        /// <summary>Os que passam neste pavimento. Nenhum sem descida.</summary>
        public IReadOnlyList<TuboDaDescida> Tubos { get; }
        /// <summary>A ventilação e os atingidos ficam de fora.</summary>
        public IReadOnlyList<TuboDaDescida> Preenchidos { get; }
        /// <summary>O pluvial e a ventilação por cujo lugar o desvio passa, na planta em que ele corre.</summary>
        public IReadOnlyList<TuboDaDescida> Atingidos { get; }

        /// <summary>Nulo quando a planta não mostra a linha.</summary>
        /// <param name="plano">O que vale agora: o inicial, o refinado ou o das alternativas. Nulo sem ele.</param>
        /// <param name="posicao">Zero no analisado e, abaixo dele, o índice em <see cref="CaminhoDaDescida.Pavimentos"/> mais um. −1 fora
        /// do caminho.</param>
        /// <param name="comRota">Verdadeiro no analisado e no de baixo, que mostram a rota da linha mesmo fora do caminho.</param>
        public static PrumadaNaPlanta De(LocalAnalisado linha, PlanoDeTransicoes plano, int posicao, bool comRota)
        {
            bool peloCaminho = linha.Descida != null && posicao >= 0;
            if (!peloCaminho && !comRota) return null;
            OpcaoDeTransicao desvio = peloCaminho ? plano?.Para(linha) : null;
            int abaixoDele = desvio == null ? -1 : posicao - 1 - desvio.Indice; // zero no andar do desvio
            var shafts = new List<LocalDeShaft>();
            var tubos = new List<TuboDaDescida>();
            var rotas = new List<Rota>();
            if (comRota) rotas.AddRange(linha.Trecho1);
            if (abaixoDele <= 0)
            {
                shafts.Add(linha.Local);
                if (peloCaminho) tubos.AddRange(TubosDaTransicao.NoAndar(linha.Descida, posicao - 1));
            }
            if (abaixoDele == 0) rotas.AddRange(desvio.Local.Trecho1);
            if (abaixoDele >= 0)
            {
                tubos.AddRange(TubosDaTransicao.NoAndar(desvio.Local.Descida, abaixoDele - 1));
                if (desvio.NoModelo) shafts.Add(desvio.Local.Local);
            }
            var noCaminho = abaixoDele == 0 ? plano.NoCaminho(desvio) : posicao == 0 ? linha.Simulacao?.NoCaminho : null;
            return new PrumadaNaPlanta(linha, shafts, abaixoDele >= 0 && !desvio.NoModelo ? desvio.Local.Local : null, rotas,
                comRota ? linha.Trecho2 : null, tubos, noCaminho ?? Array.Empty<TuboNoCaminho>());
        }
    }
}
