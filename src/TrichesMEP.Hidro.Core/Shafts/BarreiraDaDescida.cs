using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que os tubos de um shaft encontram numa barreira da descida. A primeira é a laje do pavimento analisado; as outras,
    /// os pavimentos do caminho, cada um com a laje de piso dele.</summary>
    internal sealed class BarreiraDaDescida
    {
        // Em volta do tubo, nas peças em que não importa quanto ele entra. Com o toque de 0,1 mm da conta de sobrepor, vale até 9,1 mm.
        private const double MargemMm = 9;
        private const double EntradaNaParedeMm = 20; // até aqui, o tubo só pega o acabamento
        private const double ForaDoShaftMm = 50; // o bloco de um pavimento pode ser pouco maior que o do outro

        private readonly RegioesDaBarreira _regioes;
        private readonly Ponto _direcao;
        private readonly RegiaoEmPlanta _shaftCrescido;

        private BarreiraDaDescida(RegioesDaBarreira regioes, LocalDeShaft shaft)
        {
            _regioes = regioes; _direcao = shaft.Direcao;
            _shaftCrescido = new RegiaoEmPlanta(shaft.Recuado(-ForaDoShaftMm, -ForaDoShaftMm));
            Ponto[] alcance = shaft.Recuado(-GeradorDeCandidatos.ApoioEmbaixoMm, -GeradorDeCandidatos.ApoioEmbaixoMm);
            if (regioes.Apoios != null && !regioes.Apoios.Any(a => a.Sobrepoe(alcance)))
                DoShaft = new ObstaculoDaDescida(MotivoDaDescida.LongeDaParede, null, null, regioes.Pavimento);
        }

        internal static IReadOnlyList<BarreiraDaDescida> De(CaminhoDaDescida caminho, LocalDeShaft shaft) =>
            caminho.Barreiras.Select(regioes => new BarreiraDaDescida(regioes, shaft)).ToList();

        /// <summary>O que para a prumada em qualquer posição dos tubos: nenhum pilar nem parede por perto. Nulo quando há.</summary>
        internal ObstaculoDaDescida DoShaft { get; }

        /// <summary>O que para o tubo com o centro neste ponto ou, sem nada que o pare, os avisos: um por motivo, o da peça mais
        /// grave.</summary>
        internal (ObstaculoDaDescida Para, IReadOnlyList<ObstaculoDaDescida> Avisos) DoTubo(Ponto centro, double externoMm)
        {
            // O quadrado segue o shaft, e não os eixos do modelo: o prédio girado dá a mesma resposta.
            double meioLadoMm = externoMm / 2 + MargemMm;
            Ponto Canto(double naLargura, double naProfundidade) => Somar(Somar(centro, _direcao, naLargura * meioLadoMm),
                LocalDeShaft.Frente(_direcao), naProfundidade * meioLadoMm);
            Ponto[] comMargem = { Canto(-1, -1), Canto(1, -1), Canto(1, 1), Canto(-1, 1) };
            // Nenhuma regra olha além da folga que avisa nem dos cantos do quadrado.
            double alcanceMm = Math.Max(externoMm / 2 + GradeDeRotas.FolgaDeObstaculoMm, meioLadoMm * Math.Sqrt(2));

            var avisos = new List<ObstaculoDaDescida>();
            foreach (var (obstaculo, regiao) in _regioes.PertoDe(centro, alcanceMm))
            {
                ObstaculoDaDescida achado =
                    obstaculo.Motivo is MotivoDaDescida.Estrutura or MotivoDaDescida.VigaNoSolo or MotivoDaDescida.DentroDaParede
                    ? PelaMedida(obstaculo, regiao, centro, externoMm) : regiao.Sobrepoe(comMargem) ? obstaculo : null;
                if (achado == null || achado.Motivo == MotivoDaDescida.DentroDaParede && EhOShaft(regiao)) continue;
                if (achado.Motivo <= MotivoDaDescida.LongeDaParede) return (achado, Array.Empty<ObstaculoDaDescida>());
                avisos.Add(achado);
            }
            return (null, avisos.Count > 1 ? MaisGraves(avisos) : avisos);
        }

        /// <summary>A parede que cabe no shaft é ele mesmo, que a arquitetura desenha cheio em cada pavimento.</summary>
        private bool EhOShaft(RegiaoEmPlanta parede) => parede.Contorno.All(canto => _shaftCrescido.Cobre(canto, Medida.Epsilon));

        // Na estrutura e na parede, conta quanto falta para o tubo encostar ou quanto ele entra.
        private static ObstaculoDaDescida PelaMedida(ObstaculoDaDescida obstaculo, RegiaoEmPlanta regiao, Ponto centro,
            double externoMm)
        {
            ObstaculoDaDescida Aviso(MotivoDaDescida motivo, double medidaMm) =>
                new ObstaculoDaDescida(motivo, obstaculo.Peca, medidaMm, obstaculo.Pavimento);
            double folgaMm = Medida.SemRuido(regiao.DistanciaComSinalMm(centro) - externoMm / 2);
            double entraMm = Math.Min(-folgaMm, externoMm);
            if (obstaculo.Motivo == MotivoDaDescida.DentroDaParede)
                return entraMm > EntradaNaParedeMm ? Aviso(MotivoDaDescida.DentroDaParede, entraMm) : null;
            if (entraMm > GeradorDeCandidatos.RecuoDeContatoMm)
                return obstaculo.Motivo == MotivoDaDescida.VigaNoSolo ? Aviso(MotivoDaDescida.VigaNoSolo, entraMm) : obstaculo;
            return folgaMm < GradeDeRotas.FolgaDeObstaculoMm ? Aviso(MotivoDaDescida.PoucaFolga, Math.Max(0, folgaMm)) : null;
        }

        // A menor folga ou a maior entrada; sem medida, a primeira peça.
        private static IReadOnlyList<ObstaculoDaDescida> MaisGraves(IEnumerable<ObstaculoDaDescida> avisos) => avisos
            .GroupBy(a => a.Motivo)
            .Select(doMotivo => doMotivo.OrderBy(a => a.Motivo == MotivoDaDescida.PoucaFolga ? a.MedidaMm : -a.MedidaMm).First())
            .ToList();
    }

    /// <summary>O que há numa barreira, para qualquer shaft do caminho: cada região que para o tubo ou só avisa, num índice por célula de
    /// 1 m, e os apoios.</summary>
    internal sealed class RegioesDaBarreira
    {
        private const double CelulaMm = 1000;
        private const double RecuoDoVaoMm = 60; // em cada ponta

        private static readonly Regex NomeNaReferencia = new Regex(@"^\D+(?=\d)");

        // Na ordem em que valem: o motivo e, em cada um, a peça.
        private readonly IReadOnlyList<(ObstaculoDaDescida Obstaculo, RegiaoEmPlanta Regiao)> _todas;
        // Só as células em que algum tubo foi conferido: o elemento perdido longe do prédio não pesa.
        private readonly ConcurrentDictionary<(double, double, double), (ObstaculoDaDescida Obstaculo, RegiaoEmPlanta Regiao)[]>
            _porCelula = new ConcurrentDictionary<(double, double, double), (ObstaculoDaDescida, RegiaoEmPlanta)[]>();

        private RegioesDaBarreira(string pavimento, IEnumerable<(MotivoDaDescida Motivo, string Peca, RegiaoEmPlanta Regiao)> regioes,
            IReadOnlyList<RegiaoEmPlanta> apoios)
        {
            Pavimento = pavimento; Apoios = apoios;
            _todas = regioes.OrderBy(r => r.Motivo).ThenBy(r => r.Peca, StringComparer.Ordinal)
                .Select(r => (new ObstaculoDaDescida(r.Motivo, r.Peca, null, pavimento), r.Regiao)).ToList();
        }

        internal string Pavimento { get; }
        /// <summary>Nulos onde não se confere se há apoio por perto: no pavimento analisado e no que não teve a arquitetura lida.</summary>
        internal IReadOnlyList<RegiaoEmPlanta> Apoios { get; }

        /// <summary>A laje do pavimento analisado e, depois, cada pavimento do caminho.</summary>
        internal static IReadOnlyList<RegioesDaBarreira> De(CaminhoDaDescida caminho)
        {
            List<PavimentoDaDescida> deCimaParaBaixo = caminho.Pavimentos.Prepend(caminho.Analisado).ToList();
            return deCimaParaBaixo.Select((pavimento, i) =>
            {
                bool sobreOSolo = caminho.Saida.NoSolo && i == deCimaParaBaixo.Count - 1;
                return i == 0 ? DaLaje(pavimento, sobreOSolo)
                    : DoPavimento(pavimento, deCimaParaBaixo[i - 1], caminho.AreasSemTubo, sobreOSolo);
            }).ToList();
        }

        /// <summary>As que ficam a até <paramref name="alcanceMm"/> da célula do ponto, na ordem em que valem.</summary>
        internal IReadOnlyList<(ObstaculoDaDescida Obstaculo, RegiaoEmPlanta Regiao)> PertoDe(Ponto ponto, double alcanceMm) =>
            _porCelula.GetOrAdd((Math.Floor(ponto.X / CelulaMm), Math.Floor(ponto.Y / CelulaMm), alcanceMm), NaCelula);

        private (ObstaculoDaDescida, RegiaoEmPlanta)[] NaCelula((double Coluna, double Linha, double AlcanceMm) celula)
        {
            double oesteMm = celula.Coluna * CelulaMm - celula.AlcanceMm, lesteMm = (celula.Coluna + 1) * CelulaMm + celula.AlcanceMm;
            double sulMm = celula.Linha * CelulaMm - celula.AlcanceMm, norteMm = (celula.Linha + 1) * CelulaMm + celula.AlcanceMm;
            Ponto[] emVolta = { new Ponto(oesteMm, sulMm, 0), new Ponto(lesteMm, sulMm, 0), new Ponto(lesteMm, norteMm, 0),
                new Ponto(oesteMm, norteMm, 0) };
            return _todas.Where(r => r.Regiao.Sobrepoe(emVolta)).ToArray();
        }

        // Do analisado, só a estrutura: o resto é de quem escolhe o lugar do shaft.
        private static RegioesDaBarreira DaLaje(PavimentoDaDescida analisado, bool sobreOSolo)
        {
            PavimentoLido lido = analisado.Pavimento;
            IEnumerable<Prisma> estrutura = lido.VigasDoPiso.Concat(lido.VigasNoMeio)
                .Concat(lido.Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural, CategoriaDoPrisma.NaoClassificado));
            return new RegioesDaBarreira(analisado.Nome, DaEstrutura(estrutura, lido, sobreOSolo), null);
        }

        private static RegioesDaBarreira DoPavimento(PavimentoDaDescida pavimento, PavimentoDaDescida acima,
            IReadOnlyList<RegiaoEmPlanta> areasSemTubo, bool sobreOSolo)
        {
            PavimentoLido lido = pavimento.Pavimento;
            // A viga entre os dois pavimentos já conta no de cima, em que ela é do piso.
            var doPisoDeCima = new HashSet<(string, double, double)>(acima.Pavimento.VigasDoPiso
                .Select(v => (v.Referencia, v.FundoMm, v.TopoMm)));
            IEnumerable<Prisma> estrutura = lido.EstruturaNoTeto.Union(lido.VigasDoPiso)
                .Where(e => !doPisoDeCima.Contains((e.Referencia, e.FundoMm, e.TopoMm)));
            var regioes = pavimento.AreasSemShaft.Concat(areasSemTubo).Select(a => (MotivoDaDescida.AreaMarcada, (string)null, a))
                .Concat(lido.Da(CategoriaDoPrisma.Escada).Select(e => (MotivoDaDescida.Escada, Nome(e.Referencia), e.Regiao)))
                .Concat(pavimento.Vagas.Select(v => (MotivoDaDescida.Vaga, (string)null, v)))
                .Concat(DaEstrutura(estrutura, lido, sobreOSolo));
            if (!lido.ArquiteturaLida) return new RegioesDaBarreira(pavimento.Nome, regioes, null);

            regioes = regioes.Concat(lido.Da(CategoriaDoPrisma.PortaOuJanela).Select(v => DoVao(v, lido.EhPorta(v))))
                .Concat(DasPecas(pavimento.Pecas))
                .Concat(lido.Da(CategoriaDoPrisma.ParedeLeve).Where(p => !GeradorDeCandidatos.EhParedeFina(p))
                    .Select(p => (MotivoDaDescida.DentroDaParede, Nome(p.Referencia), p.Regiao)));
            return new RegioesDaBarreira(pavimento.Nome, regioes,
                lido.Apoios.Where(a => !GeradorDeCandidatos.EhParedeFina(a)).Select(a => a.Regiao).ToList());
        }

        /// <param name="sobreOSolo">Com o solo embaixo do pavimento, a viga do piso é baldrame.</param>
        private static IEnumerable<(MotivoDaDescida, string, RegiaoEmPlanta)> DaEstrutura(IEnumerable<Prisma> elementos,
            PavimentoLido pavimento, bool sobreOSolo) => elementos.Select(e => (
                sobreOSolo && pavimento.VigasDoPiso.Contains(e) ? MotivoDaDescida.VigaNoSolo : MotivoDaDescida.Estrutura,
                Nome(e.Referencia, e.Categoria == CategoriaDoPrisma.ParedeEstrutural ? "parede estrutural" : null), e.Regiao));

        private static (MotivoDaDescida, string, RegiaoEmPlanta) DoVao(Prisma vao, bool porta) =>
            (porta ? MotivoDaDescida.Porta : MotivoDaDescida.Janela, Nome(vao.Referencia, porta ? "porta" : "janela"),
                FrenteDeVao.De(vao.Regiao.Contorno, RecuoDoVaoMm));

        // A lavadora e o chuveiro não ocupam o lugar do tubo.
        private static IEnumerable<(MotivoDaDescida, string, RegiaoEmPlanta)> DasPecas(IEnumerable<PecaLida> pecas)
        {
            foreach (PecaLida peca in pecas)
                switch (peca.Tipo)
                {
                    case TipoDePeca.Bacia:
                    case TipoDePeca.Pia:
                    case TipoDePeca.Tanque:
                    case TipoDePeca.Lavatorio:
                    case TipoDePeca.Banheira:
                        yield return (MotivoDaDescida.Louca, Nome(peca.Referencia), peca.Corpo);
                        break;
                    case TipoDePeca.Bancada:
                        yield return (MotivoDaDescida.Bancada, Nome(peca.Referencia), peca.Corpo);
                        break;
                    case TipoDePeca.Box:
                        yield return (MotivoDaDescida.VidroDeBox, Nome(peca.Referencia), FrenteDeVao.De(peca.Corpo.Contorno, recuoMm: 0));
                        break;
                }
        }

        // Do nome do leitor ao da descida: "Porta ou janela 30 (ARQ)" vira "porta 30 (ARQ)", e "Viga 7 (EST)", "viga 7 (EST)".
        private static string Nome(string referencia, string daPeca = null) => string.IsNullOrEmpty(referencia) ? referencia
            : daPeca != null ? NomeNaReferencia.Replace(referencia, daPeca + " ")
            : char.ToLowerInvariant(referencia[0]) + referencia.Substring(1);
    }
}
