using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public enum TipoPecaSanitaria
    {
        Bacia, Lavatorio, PiaCozinha, RaloSeco, RaloSifonado, CaixaSifonada, Chuveiro, Tanque, Desconhecido,
        MaquinaLavarLouca, MaquinaLavarRoupa, MictorioValvula, MictorioCaixa, MictorioAutomatico
    }
    public enum TipoTrechoSanitario { Esgoto, Gordura, Ventilacao, Servico }
    public enum SaidaDeVentilacao { Original, PeloTopo, TeInclinadoComJoelho45 }

    public sealed class EntradaCaixaSanitaria
    {
        public EntradaCaixaSanitaria(Ponto pontoMm, double dnMm) { PontoMm = pontoMm; DnMm = dnMm; }
        public Ponto PontoMm { get; }
        public double DnMm { get; }
        public Ponto? Direcao { get; set; }
        public IReadOnlyList<int> FontesLigadas { get; set; } = Array.Empty<int>();
    }

    public sealed class PecaSanitaria
    {
        public PecaSanitaria(int id, TipoPecaSanitaria tipo, Ponto saidaMm, double dnMm)
        { Id = id; Tipo = tipo; SaidaMm = saidaMm; DnMm = dnMm; }
        public int Id { get; }
        public TipoPecaSanitaria Tipo { get; }
        public Ponto SaidaMm { get; }
        public double DnMm { get; }
        public Ponto? DirecaoSaida { get; set; }
        public double? UhcInformada { get; set; }
        public double? DiametroCorpoMm { get; set; }
        public double? FechoHidricoMm { get; set; }
        public string UnidadeAutonoma { get; set; }
        public bool GiroDeCaixaBloqueado { get; set; }
        public IReadOnlyList<EntradaCaixaSanitaria> Entradas { get; set; } = Array.Empty<EntradaCaixaSanitaria>();
    }

    public sealed class TrechoSanitario
    {
        internal TrechoSanitario(Ponto inicio, Ponto fim, double dn, double uhc, TipoTrechoSanitario tipo, int? peca)
        { InicioMm = inicio; FimMm = fim; DnMm = dn; Uhc = uhc; Tipo = tipo; PecaId = peca; }
        public Ponto InicioMm { get; }
        public Ponto FimMm { get; }
        public double DnMm { get; }
        public double Uhc { get; }
        public TipoTrechoSanitario Tipo { get; }
        public int? PecaId { get; }
        public SaidaDeVentilacao SaidaVentilacao { get; internal set; }
        public bool ReducaoExcentricaMedida { get; internal set; }
        public PlanoDaJuncaoLateral JuncaoMedida { get; internal set; }
        // Chega pela porta lateral da junção com a queda dela (tronco × cos 45°), não a do trecho até o centro.
        public bool EntradaLateralPelaPeca => PortaLateralMm > 0;
        // Da face da porta lateral ao centro da junção (PlanejadorSanitario.PortaLateralDaJuncao); 0 fora da porta lateral.
        public double PortaLateralMm { get; internal set; }
        // No 1º trecho da ventilação da caixa: a bacia sem tê próprio que ele também ventila (NBR 8160, tabela 8).
        public int? VentilaPecaId { get; internal set; }
        public TrechoSanitario ComEixo(Ponto inicio, Ponto fim) =>
            new TrechoSanitario(inicio,fim,DnMm,Uhc,Tipo,PecaId)
            { ReducaoExcentricaMedida=ReducaoExcentricaMedida, JuncaoMedida=JuncaoMedida, SaidaVentilacao=SaidaVentilacao,
              PortaLateralMm=PortaLateralMm, VentilaPecaId=VentilaPecaId };
        // A declividade que o projeto pede: até a face da porta lateral, quando o trecho entra por ela. Da face ao centro, a peça desce
        // com o tronco DN 100 × cos 45°, como em PlanejadorSanitario.CreditoDaPortaLateral.
        public double? DeclividadeAteAFace
        {
            get
            {
                if (!EntradaLateralPelaPeca) return DeclividadePercentual;
                double horizontal = RotaRamal.Horizontal(InicioMm, FimMm);
                if (horizontal <= PortaLateralMm + Medida.Epsilon) return DeclividadePercentual;
                return 100 * (InicioMm.Z - FimMm.Z - DeclividadeRamal.MinimoUsual(100) / 100 * Math.Sqrt(.5) * PortaLateralMm)
                    / (horizontal - PortaLateralMm);
            }
        }
        public double? DeclividadePercentual
        {
            get
            {
                double horizontal = RotaRamal.Horizontal(InicioMm, FimMm);
                return horizontal <= Medida.Epsilon ? (double?)null : 100 * Math.Abs(FimMm.Z - InicioMm.Z) / horizontal;
            }
        }
    }

    public sealed class AlternativaSanitaria
    {
        internal AlternativaSanitaria(string nome, List<TrechoSanitario> trechos, List<string> pendencias)
        { Nome = nome; Trechos = trechos.AsReadOnly(); Pendencias = pendencias.AsReadOnly(); }
        internal double DeficitBolsasMm { get; set; }
        internal bool ReducaoNaJuncao { get; set; }
        public string Nome { get; }
        public IReadOnlyList<TrechoSanitario> Trechos { get; }
        public IReadOnlyList<string> Pendencias { get; }
        public IReadOnlyList<DestinoSanitario> DestinosAtendidos { get; internal set; } = Array.Empty<DestinoSanitario>();
    }
}
