using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Uma reserva e seus desvios no pavimento Indice do caminho original, de cima para baixo.</summary>
    public sealed class OpcaoDeTransicao
    {
        public OpcaoDeTransicao(IReadOnlyList<LocalAnalisado> origens, int indice, LocalAnalisado local,
            IReadOnlyList<PrumadaDeEntrada> prumadas, double descidaDaCurvaMm)
            : this(origens, indice, local, prumadas, descidaDaCurvaMm, null, null) { }

        public OpcaoDeTransicao(IReadOnlyList<LocalAnalisado> origens, int indice, LocalAnalisado local,
            IReadOnlyList<PrumadaDeEntrada> prumadas, double descidaDaCurvaMm, AlturasDoPavimento alturas,
            IReadOnlyList<RegiaoEmPlanta> areasSemTubo)
        {
            // A reserva do modelo pode atender origens que hoje não formariam um grupo, e pode ter saído do alcance das rotas.
            string codigo = local?.Verificacao.JaInserido;
            if (origens == null || origens.Count == 0 || origens.Any(o => !TubosDaTransicao.DoTipo(o)) ||
                origens.Count > 1 && codigo == null && TubosDaTransicao.MotivoDoGrupo(origens) != null)
                throw new ArgumentException("Confira as origens da transição.", nameof(origens));
            var caminho = origens[0].Descida.Caminho;
            if (indice < 0 || indice >= caminho.Pavimentos.Count || indice >= origens[0].Descida.Vencidos)
                throw new ArgumentOutOfRangeException(nameof(indice));
            var nivel = caminho.Pavimentos[indice];
            if (local?.Descida == null || !local.Viavel || codigo == null && !local.ComprimentoMm.HasValue ||
                Math.Abs(local.Descida.Caminho.Analisado.Pavimento.NivelMm - nivel.Pavimento.NivelMm) > Medida.Epsilon)
                throw new ArgumentException("A posição precisa ter rota e descida no nível escolhido.", nameof(local));
            Origens = origens.ToList().AsReadOnly();
            Indice = indice;
            Local = local;
            Prumadas = prumadas.ToList().AsReadOnly();
            SemLugarParaAsBolsas = origens.Count > 1 && origens.Any(o => !PassagemComercial.CabeNaFila(o.Local, o.Descida.Tubos));
            Simulacao = local.Simulacao ?? (alturas == null ? SimulacaoDoDesvio.De(local, prumadas, descidaDaCurvaMm)
                : SimulacaoDoDesvio.De(local, prumadas, descidaDaCurvaMm, alturas, areasSemTubo));
            string onde = Antecipada ? $"Em {nivel.Nome}, antes da parada em {origens[0].Descida.Pavimento}" : $"Em {nivel.Nome}";
            string forro = RebaixoMm == 0 ? "forro atual" : $"rebaixo de {Numero(RebaixoMm)} mm";
            string lugar = NoModelo ? TextoDosInseridos.Codigo(codigo) + ", já inserido" : TextoDeShafts.DoLocal(local);
            Descricao = $"{onde}. {TextoDaDescida.Lista(origens.Select(o => o.Lugar.Nome))} em {lugar}. " +
                (SemRota ? "Sem rota até ele." : $"Percurso em planta de {Numero(PercursoMm / 1000, "0.00")} m, {forro}.");
            if (local.SobraMm >= 0 && local.SobraMm < LocalEmAnalise.SobraQueAvisaMm)
                Descricao += local.SobraMm < 0.1 ? " Sobra de queda inferior a 0,1 mm." :
                    $" Sobra de queda de {Numero(Math.Floor(local.SobraMm.Value * 10) / 10, "0.#")} mm.";
            if (local.Descida.Avisos.Count > 0)
                Descricao += " " + TextoDaDescida.Motivo(local.Descida) + ".";
        }

        public IReadOnlyList<LocalAnalisado> Origens { get; }
        public int Indice { get; }
        public LocalAnalisado Local { get; }
        public IReadOnlyList<PrumadaDeEntrada> Prumadas { get; }
        public SimulacaoDoDesvio Simulacao { get; }
        public string Descricao { get; }
        /// <summary>A reserva já está inserida: o plano parte dela, e nada nela é proposta.</summary>
        internal bool NoModelo => Local.Verificacao.JaInserido != null;
        /// <summary>Só acontece com a reserva do modelo: nenhum caminho chega a ela, e não há o que montar.</summary>
        internal bool SemRota => Local.Trecho1.Count == 0;
        internal bool PlanoInicial { get; set; }
        /// <summary>A montagem da reserva comum não muda os tubos de lugar nos shafts de origem. Se em algum deles falta lugar para as
        /// bolsas, ela não monta.</summary>
        internal bool SemLugarParaAsBolsas { get; }
        public bool Antecipada => Indice + 1 < Origens[0].Descida.Vencidos;
        public double RebaixoMm => Math.Max(0, -(TextoDeShafts.SobraInteiraMm(Local) ?? 0));
        // Uma bancada atingida por três tubos representa uma única interferência a resolver nesse pavimento.
        internal int Alertas => Local.Descida.Avisos.Select(a => (a.Motivo, a.Pavimento, a.Peca)).Distinct().Count() +
            Local.Avisos.Distinct().Count();
        internal double PercursoMm => Simulacao.Eixos.Count == Local.Trecho1.Count
            ? Simulacao.Eixos.Sum(e => e.PercursoMm) : Local.ComprimentoMm.Value;

        // Até o desvio, a prumada passa pelos andares da origem. Dali para baixo, vale a descida nova.
        internal IEnumerable<ObstaculoDaDescida> AvisosDaPrumada(LocalAnalisado origem)
        {
            var caminho = origem.Descida.Caminho;
            var acima = caminho.Pavimentos.Take(Indice).Select(p => p.Nome).Prepend(caminho.Analisado.Nome).ToList();
            return Local.Descida.Avisos.Concat(origem.Descida.Avisos.Where(a => acima.Contains(a.Pavimento)));
        }

        // A descida nova continua abaixo do desvio. Quando a outra ainda vem reta, ela ocupa a posição de origem.
        internal bool IncompativelCom(OpcaoDeTransicao outra)
        {
            if (Local.Local.Sobrepoe(outra.Local.Local.Retangulo)) return true;
            if (Indice < outra.Indice) return outra.Origens.Any(AtingeVertical) ||
                outra.Atravessa(TubosDaTransicao.NoAndar(Local.Descida, outra.Indice - Indice - 1));
            if (Indice > outra.Indice) return outra.IncompativelCom(this);
            if (Simulacao.InterfereCom(outra.Simulacao)) return true;
            // Entre reservas independentes, evite também um mesmo eixo em planta, ainda que as cotas sejam diferentes.
            foreach (var a in Local.Trecho1)
            foreach (var b in outra.Local.Trecho1)
            {
                var par = new[] { a, b };
                if (TransicaoCompartilhada.MesmaChegada(par) || TransicaoCompartilhada.MaiorTrechoComumMm(par) > 0) return true;
            }
            return false;
        }

        /// <summary>A mesma pergunta com as curvas montadas, em que as bolsas ocupam mais que o tubo.</summary>
        internal bool EncostaEm(OpcaoDeTransicao outra) => IncompativelCom(outra) || Indice == outra.Indice &&
            Simulacao.Eixos.Any(x => outra.Simulacao.Eixos.Any(y => x.InterfereCom(y, true)));

        /// <summary>O plano aceita, com aviso, o desvio que passa pelo pluvial ou pela ventilação de outra origem. Trocar um traçado que já
        /// serve por outro não pode criar esse aviso.</summary>
        internal bool EncostaEmOuPassaPeloPluvial(OpcaoDeTransicao outra)
        {
            return EncostaEm(outra) || Indice == outra.Indice && (Passa(this, outra) || Passa(outra, this));

            bool Passa(OpcaoDeTransicao rota, OpcaoDeTransicao dona) => rota.Simulacao.Eixos.Any(e =>
                dona.Origens.Any(o => PassagemComercial.InterceptaVertical(e, TubosDaTransicao.NoAndar(o.Descida, dona.Indice), true)) ||
                PassagemComercial.InterceptaVertical(e, dona.Local.Descida.Tubos, false));
        }

        internal bool AtingeVertical(LocalAnalisado reta) => Local.Local.Sobrepoe(reta.Local.Retangulo) ||
            Atravessa(TubosDaTransicao.NoAndar(reta.Descida, Indice));

        internal bool Atravessa(IEnumerable<TuboDaDescida> verticais)
        {
            foreach (var tubo in verticais)
            foreach (var eixo in Simulacao.Eixos)
                if (eixo.AtingeVertical(tubo)) return true;
            return false;
        }
    }
}
