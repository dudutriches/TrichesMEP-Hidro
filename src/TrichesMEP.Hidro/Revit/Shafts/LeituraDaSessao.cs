using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Os pavimentos lidos do modelo e, deles, os dois da análise: o analisado e o de baixo, com as alturas lidas, sem as que o
    /// usuário informa.</summary>
    internal sealed class LeituraDaSessao
    {
        // Com as cotas de quando foram lidos: o Level mostra sempre a de agora.
        private readonly List<(int Nivel, double CotaPes, int Acima, double CotaDeCimaPes)> _pares;
        private readonly IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> _fontes;
        private readonly LeituraDosPavimentos _lidos;
        private readonly List<int> _daAnalise; // onde estão, entre os lidos, o analisado e, se há, o de baixo

        /// <param name="niveis">Os da análise, que estão entre os <paramref name="pavimentos"/>.</param>
        /// <param name="lidos">A leitura dos <paramref name="pavimentos"/>, na ordem deles.</param>
        internal LeituraDaSessao((Level Analisado, Level Acima, Level Abaixo) niveis,
            IReadOnlyList<(Level Nivel, Level Acima)> pavimentos,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, LeituraDosPavimentos lidos)
            : this(niveis, Pares(pavimentos), fontes, lidos) { }

        private LeituraDaSessao((Level Analisado, Level Acima, Level Abaixo) niveis,
            List<(int Nivel, double CotaPes, int Acima, double CotaDeCimaPes)> pares,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, LeituraDosPavimentos lidos)
        {
            _pares = pares; _fontes = fontes; _lidos = lidos;
            (Analisado, Acima, Abaixo) = niveis;
            _daAnalise = Posicoes(pares, Pares(DaAnalise(niveis)));
            DoAnalisado = lidos.Pavimentos[_daAnalise[0]];
            DoAbaixo = Abaixo == null ? null : lidos.Pavimentos[_daAnalise[1]];
            AlturasDoAnalisado = new AlturasDoPavimento(DoAnalisado.Pavimento, AlturasInformadas.Nenhuma);
            AlturasDoAbaixo = DoAbaixo == null ? null : new AlturasDoPavimento(DoAbaixo.Pavimento, AlturasInformadas.Nenhuma);
        }

        internal Level Analisado { get; }
        internal Level Acima { get; }
        /// <summary>Nulo sem pavimento de baixo, como <see cref="DoAbaixo"/> e <see cref="AlturasDoAbaixo"/>.</summary>
        internal Level Abaixo { get; }
        internal LeituraDoPavimento DoAnalisado { get; }
        internal LeituraDoPavimento DoAbaixo { get; }
        internal AlturasDoPavimento AlturasDoAnalisado { get; }
        internal AlturasDoPavimento AlturasDoAbaixo { get; }
        internal IReadOnlyList<FonteDoModelo> Fontes => _fontes.Select(par => par.Fonte).ToList();
        /// <summary>Só as dos pavimentos da análise, como os <see cref="Avisos"/>: os lidos podem ser mais.</summary>
        internal IReadOnlyList<string> Pendencias => _lidos.PendenciasDos(_daAnalise);
        internal IReadOnlyList<string> Avisos => _lidos.AvisosDos(_daAnalise);

        /// <summary>Os pavimentos de uma análise: o analisado e, se há, o de baixo.</summary>
        internal static IReadOnlyList<(Level Nivel, Level Acima)> DaAnalise((Level Analisado, Level Acima, Level Abaixo) niveis)
        {
            var pavimentos = new List<(Level, Level)> { (niveis.Analisado, niveis.Acima) };
            if (niveis.Abaixo != null) pavimentos.Add((niveis.Abaixo, niveis.Analisado));
            return pavimentos;
        }

        /// <summary>Se todos os pavimentos pedidos estão entre os lidos, com as cotas, as fontes e os papéis de agora.</summary>
        internal bool Serve(IReadOnlyList<(Level Nivel, Level Acima)> pavimentos,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes) =>
            Serve(_pares, Papeis(_fontes), Pares(pavimentos), Papeis(fontes)) &&
            MesmasFontes(fontes.Select(par => par.Fonte).ToList(), Fontes);

        /// <summary>A mesma leitura, que tem de servir, com os níveis de agora. Só quando eles mudam as alturas são medidas de novo.
        /// </summary>
        internal LeituraDaSessao Para((Level Analisado, Level Acima, Level Abaixo) niveis) =>
            Analisado.Id == niveis.Analisado.Id && Acima.Id == niveis.Acima.Id && Equals(Abaixo?.Id, niveis.Abaixo?.Id)
                ? this : new LeituraDaSessao(niveis, _pares, _fontes, _lidos);

        internal static bool MesmasFontes(IReadOnlyList<FonteDoModelo> agora, IReadOnlyList<FonteDoModelo> antes) =>
            agora.Count == antes.Count && agora.Zip(antes, MesmaFonte).All(igual => igual);

        // O vínculo recarregado volta com outro documento, e o de antes deixa de valer.
        private static bool MesmaFonte(FonteDoModelo agora, FonteDoModelo antes) => agora.Id == antes.Id &&
            agora.Carregada == antes.Carregada &&
            (!agora.Carregada || (antes.Documento.IsValidObject && antes.Documento.Equals(agora.Documento)));

        // Só ids, cotas e papéis: fora do Revit, onde os testes rodam, não há Level.
        private static bool Serve(IReadOnlyList<(int Nivel, double CotaPes, int Acima, double CotaDeCimaPes)> lidos,
            IReadOnlyList<(string Fonte, PapelDaFonte Papel)> papeisLidos,
            IReadOnlyList<(int Nivel, double CotaPes, int Acima, double CotaDeCimaPes)> pedidos,
            IReadOnlyList<(string Fonte, PapelDaFonte Papel)> papeisPedidos) =>
            pedidos.All(lidos.Contains) && papeisPedidos.SequenceEqual(papeisLidos);

        private static List<int> Posicoes(List<(int, double, int, double)> lidos, List<(int, double, int, double)> pedidos) =>
            pedidos.Select(par => lidos.IndexOf(par)).ToList();

        private static List<(int, double, int, double)> Pares(IReadOnlyList<(Level Nivel, Level Acima)> pavimentos) =>
            pavimentos.Select(Par).ToList();

        private static (int, double, int, double) Par((Level Nivel, Level Acima) pavimento) => (pavimento.Nivel.Id.IntegerValue,
            pavimento.Nivel.ProjectElevation, pavimento.Acima.Id.IntegerValue, pavimento.Acima.ProjectElevation);

        private static List<(string, PapelDaFonte)> Papeis(IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes) =>
            fontes.Select(par => (par.Fonte.Id, par.Papel)).ToList();
    }
}
