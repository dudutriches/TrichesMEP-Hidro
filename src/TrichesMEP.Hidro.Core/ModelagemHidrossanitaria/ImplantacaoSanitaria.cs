using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class ContextoImplantacao
    {
        /// <summary>Rumo em planta para a ponta livre de cada rede sem receptor selecionado.</summary>
        public Ponto? DirecaoSaidaPreferida { get; set; }
        public IReadOnlyList<DestinoSanitario> Destinos { get; set; } = Array.Empty<DestinoSanitario>();
        public IReadOnlyList<AmbienteImplantacao> Ambientes { get; set; } = Array.Empty<AmbienteImplantacao>();
        public IReadOnlyList<GeometriaPecaImplantacao> Geometrias { get; set; } = Array.Empty<GeometriaPecaImplantacao>();
        public string Motivo { get; set; }
        public bool ParedeDoBoxObrigatoria { get; set; }
    }

    public sealed class AmbienteImplantacao
    {
        public AmbienteImplantacao(string id, IReadOnlyList<IReadOnlyList<Ponto>> contornosMm, IReadOnlyList<ParedeImplantacao> paredes)
        { Id = id; ContornosMm = contornosMm; Paredes = paredes; }
        public string Id { get; }
        public IReadOnlyList<IReadOnlyList<Ponto>> ContornosMm { get; }
        public IReadOnlyList<ParedeImplantacao> Paredes { get; }
        public bool BoxConfirmado { get; set; }
    }

    public sealed class ParedeImplantacao
    {
        public ParedeImplantacao(int id, Ponto inicioMm, Ponto fimMm) { Id = id; InicioMm = inicioMm; FimMm = fimMm; }
        public int Id { get; }
        public Ponto InicioMm { get; }
        public Ponto FimMm { get; }
    }

    public sealed class GeometriaPecaImplantacao
    {
        public GeometriaPecaImplantacao(int id, TipoPecaSanitaria tipo, Ponto centroMm) { Id = id; Tipo = tipo; CentroMm = centroMm; }
        public int Id { get; }
        public TipoPecaSanitaria Tipo { get; }
        public Ponto CentroMm { get; }
        public string AmbienteId { get; set; }
        public Ponto? Frente { get; set; }
        public Ponto? EixoLongitudinal { get; set; }
        public bool RaloLinear { get; set; }
        public bool Fixa { get; set; }
        public bool Selecionada { get; set; }
        public int? ParedeHospedeiraId { get; set; }
        public IReadOnlyList<Ponto> ContornoMm { get; set; } = Array.Empty<Ponto>();
        public double? RaioMm { get; set; }
    }

    public sealed class PosicaoPecaImplantacao
    {
        internal PosicaoPecaImplantacao(GeometriaPecaImplantacao g, Ponto centro, double radianos)
        {
            Id = g.Id;
            CentroOriginalMm = g.CentroMm;
            CentroPropostoMm = centro;
            RotacaoGraus = radianos * 180 / Math.PI;
            var contorno = g.ContornoMm;
            if ((contorno == null || contorno.Count < 3) && g.RaioMm.HasValue && Medida.Positivo(g.RaioMm.Value))
            {
                // Polígono circunscrito para que a verificação também cubra a borda da peça circular.
                double raio = g.RaioMm.Value / Math.Cos(Math.PI / 32);
                contorno = Enumerable.Range(0, 32).Select(i => new Ponto(g.CentroMm.X + raio * Math.Cos(i * Math.PI / 16),
                    g.CentroMm.Y + raio * Math.Sin(i * Math.PI / 16), g.CentroMm.Z)).ToArray();
            }
            ContornoPropostoMm = (contorno ?? Array.Empty<Ponto>()).Select(Transformar).ToArray();
        }
        public int Id { get; }
        public Ponto CentroOriginalMm { get; }
        public Ponto CentroPropostoMm { get; }
        public double RotacaoGraus { get; }
        public IReadOnlyList<Ponto> ContornoPropostoMm { get; }
        public bool Movida => Medida.Horizontal(CentroOriginalMm, CentroPropostoMm) > 1 || Math.Abs(RotacaoGraus) > 0.1;
        internal Ponto Girar(Ponto p)
        {
            double rad = RotacaoGraus * Math.PI / 180, c = Math.Cos(rad), s = Math.Sin(rad);
            return new Ponto(p.X * c - p.Y * s, p.X * s + p.Y * c, p.Z);
        }
        internal Ponto Transformar(Ponto p)
        {
            Ponto relativo = Girar(new Ponto(p.X - CentroOriginalMm.X, p.Y - CentroOriginalMm.Y, p.Z - CentroOriginalMm.Z));
            return new Ponto(CentroPropostoMm.X + relativo.X, CentroPropostoMm.Y + relativo.Y, CentroPropostoMm.Z + relativo.Z);
        }
        internal PecaSanitaria Transformar(PecaSanitaria p) => Movida ? NaPosicaoProposta(p) : p;
        // A peça com as bocas na posição proposta, também quando só a cota muda.
        internal PecaSanitaria NaPosicaoProposta(PecaSanitaria p) => new PecaSanitaria(p.Id, p.Tipo, Transformar(p.SaidaMm), p.DnMm)
        {
            DirecaoSaida = p.DirecaoSaida.HasValue ? Girar(p.DirecaoSaida.Value) : (Ponto?)null,
            UhcInformada = p.UhcInformada, DiametroCorpoMm = p.DiametroCorpoMm, FechoHidricoMm = p.FechoHidricoMm,
            UnidadeAutonoma = p.UnidadeAutonoma, GiroDeCaixaBloqueado = p.GiroDeCaixaBloqueado,
            Entradas = (p.Entradas ?? Array.Empty<EntradaCaixaSanitaria>()).Select(e => new EntradaCaixaSanitaria(Transformar(e.PontoMm), e.DnMm)
                { Direcao = e.Direcao.HasValue ? Girar(e.Direcao.Value) : (Ponto?)null, FontesLigadas = e.FontesLigadas }).ToArray()
        };
    }

    public sealed class ImplantacaoSanitaria
    {
        internal ImplantacaoSanitaria(string nome, AlternativaSanitaria rede, IReadOnlyList<PecaSanitaria> pecas,
            IReadOnlyList<PosicaoPecaImplantacao> posicoes, IReadOnlyList<string> pendencias)
        { Nome = nome; Rede = rede; Pecas = pecas; Posicoes = posicoes; Pendencias = pendencias; }
        public string Nome { get; }
        public AlternativaSanitaria Rede { get; }
        public IReadOnlyList<PecaSanitaria> Pecas { get; }
        public IReadOnlyList<PosicaoPecaImplantacao> Posicoes { get; }
        public IReadOnlyList<string> Pendencias { get; }
        /// <summary>Outra geometria da mesma opção para ensaiar quando a primeira fica impedida ou parcial.</summary>
        public ImplantacaoSanitaria ReservaDeMontagem { get; private set; }
        public bool Existente => !Posicoes.Any(p => p.Movida);
        public int JoelhosSaidaCaixas => PlanejadorSanitario.CustoDeRota(Rede.Trechos, Pecas).CurvasCaixa;
        public double ComprimentoEsgotoMm => ComprimentoDaRedeMm(TipoTrechoSanitario.Esgoto);
        public double ComprimentoDaRedeMm(TipoTrechoSanitario tipo) => Rede.Trechos.Where(t => t.Tipo == tipo)
            .Sum(t => Medida.Comprimento(t.InicioMm, t.FimMm));
        public ImplantacaoSanitaria ComRede(AlternativaSanitaria rede)
        {
            string nome = Nome;
            if (rede.Nome.StartsWith(Rede.Nome + " · ", StringComparison.Ordinal))
                nome += rede.Nome.Substring(Rede.Nome.Length);
            return new ImplantacaoSanitaria(nome, rede, Pecas, Posicoes, Pendencias);
        }

        public ImplantacaoSanitaria ComReservaDeMontagem(ImplantacaoSanitaria reserva) =>
            new ImplantacaoSanitaria(Nome, Rede, Pecas, Posicoes, Pendencias) { ReservaDeMontagem = reserva };
    }
}
