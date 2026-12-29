using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Os pavimentos lidos do modelo e, deles, os da análise: o analisado e o de baixo, com as alturas lidas, sem as que o
    /// usuário informa, e, com a saída do esgoto, os outros até ela.</summary>
    internal sealed class LeituraDaSessao
    {
        // Com as cotas de quando foram lidos: o Level mostra sempre a de agora.
        private readonly List<(int Nivel, double CotaPes, int Acima, double CotaDeCimaPes)> _pares;
        private readonly IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> _fontes;
        private readonly LeituraDosPavimentos _lidos;
        private readonly List<int> _posicoes; // onde estão, entre os lidos, os pavimentos da análise
        private readonly List<int> _daAnalise; // deles, os de que ela depende

        /// <param name="niveis">Os da análise, que estão entre os <paramref name="pavimentos"/>.</param>
        /// <param name="lidos">A leitura dos <paramref name="pavimentos"/>, na ordem deles.</param>
        internal LeituraDaSessao((Level Analisado, Level Acima, Level Abaixo) niveis,
            IReadOnlyList<(Level Nivel, Level Acima)> pavimentos,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, LeituraDosPavimentos lidos)
            : this(niveis, Pares(pavimentos), fontes, lidos, null, new Level[0], null) { }

        /// <param name="medida">Outra, dos mesmos três níveis, com as alturas já medidas. Nula, elas são medidas aqui.</param>
        private LeituraDaSessao((Level Analisado, Level Acima, Level Abaixo) niveis,
            List<(int Nivel, double CotaPes, int Acima, double CotaDeCimaPes)> pares,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes, LeituraDosPavimentos lidos, SaidaDoEsgoto saida,
            IReadOnlyList<Level> maisAbaixo, LeituraDaSessao medida)
        {
            _pares = pares; _fontes = fontes; _lidos = lidos;
            (Analisado, Acima, Abaixo) = niveis;
            Saida = saida;
            IReadOnlyList<(Level Nivel, Level Acima)> pavimentos = DaAnalise(niveis, maisAbaixo);
            List<int> posicoes = Posicoes(pares, Pares(pavimentos));
            _posicoes = posicoes;
            _daAnalise = CaminhoDaSessao.DasNotas(posicoes, saida).ToList();
            Atravessados = CaminhoDaSessao.Atravessados(pavimentos.Zip(posicoes, (par, posicao) =>
                (par.Nivel.Id.IntegerValue, par.Nivel.Name, lidos.Pavimentos[posicao])).ToList(), saida);
            DoAnalisado = lidos.Pavimentos[posicoes[0]];
            DoAbaixo = Abaixo == null ? null : lidos.Pavimentos[posicoes[1]];
            AlturasDoAnalisado = medida?.AlturasDoAnalisado ??
                new AlturasDoPavimento(DoAnalisado.Pavimento, AlturasInformadas.Nenhuma);
            AlturasDoAbaixo = DoAbaixo == null ? null : medida?.AlturasDoAbaixo ??
                new AlturasDoPavimento(DoAbaixo.Pavimento, AlturasInformadas.Nenhuma);
        }

        internal Level Analisado { get; }
        internal Level Acima { get; }
        /// <summary>Nulo sem pavimento de baixo, como <see cref="DoAbaixo"/> e <see cref="AlturasDoAbaixo"/>.</summary>
        internal Level Abaixo { get; }
        internal LeituraDoPavimento DoAnalisado { get; }
        internal LeituraDoPavimento DoAbaixo { get; }
        internal AlturasDoPavimento AlturasDoAnalisado { get; }
        internal AlturasDoPavimento AlturasDoAbaixo { get; }
        /// <summary>Nula: não informada.</summary>
        internal SaidaDoEsgoto Saida { get; }
        /// <summary>O analisado e, de cima para baixo, os outros que a prumada atravessa: até a saída ou, sem ela, só o de baixo.</summary>
        internal IReadOnlyList<(int Id, string Nome, LeituraDoPavimento Lido)> Atravessados { get; }
        internal IReadOnlyList<FonteDoModelo> Fontes => _fontes.Select(par => par.Fonte).ToList();
        /// <summary>Só as dos pavimentos de que a análise depende, como os <see cref="Avisos"/>: os lidos podem ser mais.</summary>
        internal IReadOnlyList<string> Pendencias => _lidos.PendenciasDos(_daAnalise);
        internal IReadOnlyList<string> Avisos => _lidos.AvisosDos(_daAnalise);

        /// <summary>As pendências e os avisos que a análise de uma das plantas teria, dela até a saída.</summary>
        internal (IReadOnlyList<string> Pendencias, IReadOnlyList<string> Avisos) NotasDe(int planta)
        {
            var dela = CaminhoDaSessao.DasNotas(_posicoes.Skip(planta).ToList(), Saida).ToList();
            return (_lidos.PendenciasDos(dela), _lidos.AvisosDos(dela));
        }

        /// <summary>Os pavimentos de uma análise, cada um com o anterior por nível de cima: o analisado, se há, o de baixo e os outros até
        /// a saída do esgoto.</summary>
        /// <typeparam name="T">O <see cref="Level"/>, que não existe fora do Revit, onde os testes rodam.</typeparam>
        internal static IReadOnlyList<(T Nivel, T Acima)> DaAnalise<T>((T Analisado, T Acima, T Abaixo) niveis,
            IReadOnlyList<T> maisAbaixo) where T : class
        {
            List<T> deCimaParaBaixo = new[] { niveis.Acima, niveis.Analisado, niveis.Abaixo }.Where(nivel => nivel != null)
                .Concat(maisAbaixo).ToList();
            return deCimaParaBaixo.Skip(1).Zip(deCimaParaBaixo, (nivel, acima) => (nivel, acima)).ToList();
        }

        /// <summary>Se todos os pavimentos pedidos estão entre os lidos, com as cotas, as fontes e os papéis de agora.</summary>
        internal bool Serve(IReadOnlyList<(Level Nivel, Level Acima)> pavimentos,
            IReadOnlyList<(FonteDoModelo Fonte, PapelDaFonte Papel)> fontes) =>
            Serve(_pares, Papeis(_fontes), Pares(pavimentos), Papeis(fontes)) &&
            MesmasFontes(fontes.Select(par => par.Fonte).ToList(), Fontes);

        /// <summary>Se as fontes foram lidas com estes papéis. A que a janela não mostra não tem papel para mudar.</summary>
        internal bool ComPapeis(IReadOnlyDictionary<string, PapelDaFonte> papeis) =>
            _fontes.All(par => !papeis.TryGetValue(par.Fonte.Id, out PapelDaFonte papel) || papel == par.Papel);

        /// <summary>A mesma leitura, que tem de servir, com os níveis de agora. Só quando eles mudam as alturas são medidas de novo.
        /// </summary>
        internal LeituraDaSessao Para((Level Analisado, Level Acima, Level Abaixo) niveis) =>
            Analisado.Id == niveis.Analisado.Id && Acima.Id == niveis.Acima.Id && Equals(Abaixo?.Id, niveis.Abaixo?.Id)
                ? this : new LeituraDaSessao(niveis, _pares, _fontes, _lidos, null, new Level[0], null);

        /// <summary>A mesma leitura, com os pavimentos até a saída do esgoto, que têm de estar entre os lidos. Com a mesma saída, é a
        /// própria: a do último pedido continua valendo para inserir.</summary>
        /// <param name="saida">Nula: não informada.</param>
        /// <param name="maisAbaixo">Os que vêm depois do de baixo. Nenhum sem a saída.</param>
        internal LeituraDaSessao AteASaida(SaidaDoEsgoto saida, IReadOnlyList<Level> maisAbaixo) => Equals(saida, Saida)
            ? this : new LeituraDaSessao((Analisado, Acima, Abaixo), _pares, _fontes, _lidos, saida, maisAbaixo, this);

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
