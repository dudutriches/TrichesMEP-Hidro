using System;
using System.Collections.Generic;
using System.Linq;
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
        // A saída para baixo recebe o tubo no prumo. Até o limite da luva, a parte dela em planta é só o desvio do desenho.
        internal bool SaidaVertical => DirecaoSaida?.Z <= -TracadoRamal.CossenoDeAlinhamento;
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
                double horizontal = Medida.Horizontal(InicioMm, FimMm);
                if (horizontal <= PortaLateralMm + Medida.Epsilon) return DeclividadePercentual;
                return 100 * (InicioMm.Z - FimMm.Z - DeclividadeRamal.MinimoUsual(100) / 100 * Math.Sqrt(.5) * PortaLateralMm)
                    / (horizontal - PortaLateralMm);
            }
        }
        public double? DeclividadePercentual
        {
            get
            {
                double horizontal = Medida.Horizontal(InicioMm, FimMm);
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
        internal bool DesenhoDoProjetista { get; set; }
        // O desenho do projetista vem antes das outras rotas quando cabe na queda, e depois delas quando não cabe.
        internal int GrupoDeEscolha => DestinoSemQueda != null ? 2 : DesenhoDoProjetista ? 0 : 1;
        // Ordem de escolha antes dos custos.
        internal (double, double, bool) Preferencia => (QuedaFaltanteMm, DeficitBolsasMm, ReducaoNaJuncao);
        public string Nome { get; }
        public IReadOnlyList<TrechoSanitario> Trechos { get; }
        public IReadOnlyList<string> Pendencias { get; }
        public IReadOnlyList<DestinoSanitario> DestinosAtendidos { get; internal set; } = Array.Empty<DestinoSanitario>();
        /// <summary>Quanto falta de queda e que ajustes de cota o motor confirmou; nulo quando o traçado chega à boca.</summary>
        public FaltaDeQueda FaltaDeQueda { get; internal set; }
        /// <summary>O destino a que o traçado, na declividade mínima, chega abaixo da boca. Ele não conta como atendido.</summary>
        public DestinoSanitario DestinoSemQueda => FaltaDeQueda?.Destino;
        public double QuedaFaltanteMm => FaltaDeQueda?.FaltaMm ?? 0;
        public IReadOnlyList<DestinoSanitario> DestinosSelecionados =>
            DestinoSemQueda == null ? DestinosAtendidos : DestinosAtendidos.Count == 0 ? new[] { DestinoSemQueda } :
                DestinosAtendidos.Append(DestinoSemQueda).OrderBy(d => d.Rede).ToArray();
        public string AvisoDeQueda => FaltaDeQueda?.Aviso;
        /// <summary>Os ramais que chegam à caixa sifonada acima da declividade máxima. Também estão nas pendências; a barra da prévia os repete.</summary>
        public IReadOnlyList<string> AvisosDeTuboIngreme { get; internal set; } = Array.Empty<string>();
        /// <summary>As pendências com a folga até a viga mais próxima, medida na montagem do Revit. Sem folga para a medida inteira, nem o aviso
        /// de queda nem a conferência que ele pede oferecem subir a caixa.</summary>
        public IReadOnlyList<string> PendenciasComFolgaDeViga(double? folgaMm) =>
            FaltaDeQueda == null ? Pendencias : ComQueda(FaltaDeQueda.ComFolgaDeViga(folgaMm)).Pendencias;

        // As etapas da ventilação trocam os trechos e as pendências; o resto da opção acompanha.
        internal AlternativaSanitaria ComTrechos(string nome, List<TrechoSanitario> trechos, List<string> pendencias) =>
            new AlternativaSanitaria(nome, trechos, pendencias)
            {
                DestinosAtendidos = DestinosAtendidos, FaltaDeQueda = FaltaDeQueda, DesenhoDoProjetista = DesenhoDoProjetista,
                AvisosDeTuboIngreme = AvisosDeTuboIngreme
            };

        // O aviso de queda e a conferência que ele pede abrem as pendências da opção: os dois mudam juntos.
        internal AlternativaSanitaria ComQueda(FaltaDeQueda queda)
        {
            var demais = Pendencias.Skip(FaltaDeQueda?.Pendencias.Length ?? 0);
            var opcao = ComTrechos(Nome, Trechos.ToList(), queda.Pendencias.Concat(demais).ToList());
            opcao.FaltaDeQueda = queda;
            return opcao;
        }
    }
}
