using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Traçados preliminares dos eixos, em mm, a partir das bocas lidas nas peças selecionadas.</summary>
    public static partial class PlanejadorSanitario
    {
        public static IReadOnlyList<AlternativaSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas)
            => Gerar(pecas, null);

        public static IReadOnlyList<AlternativaSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas,
            IReadOnlyList<DestinoSanitario> destinos) => Gerar(pecas,destinos,null);

        public static IReadOnlyList<AlternativaSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas,
            IReadOnlyList<DestinoSanitario> destinos,Ponto? direcaoSaidaPreferida)
            => GerarComRumoResolvido(pecas,destinos,ResolverRumoLivre(pecas,destinos,direcaoSaidaPreferida));

        internal static IReadOnlyList<AlternativaSanitaria> GerarComRumoResolvido(IReadOnlyList<PecaSanitaria> pecas,
            IReadOnlyList<DestinoSanitario> destinos,Ponto? rumo,CancellationToken cancelar=default)
        {
            cancelar.ThrowIfCancellationRequested();
            if (pecas == null || pecas.Count < 2) throw new ArgumentException("Selecione ao menos duas peças sanitárias.");
            if (pecas.Any(p => p == null) || pecas.Select(p => p.Id).Distinct().Count() != pecas.Count)
                throw new ArgumentException("A seleção contém peças ausentes ou repetidas.");
            foreach (var p in pecas)
            {
                if (!Medida.Finito(p.SaidaMm) || !Medida.Positivo(p.DnMm) ||
                    (p.UhcInformada.HasValue && !Medida.Positivo(p.UhcInformada.Value)))
                    throw new ArgumentException($"Peça {p.Id}: confira coordenadas, diâmetro e contribuição.");
                if (p.Tipo == TipoPecaSanitaria.Desconhecido || !Enum.IsDefined(typeof(TipoPecaSanitaria), p.Tipo))
                    throw new ArgumentException($"Peça {p.Id}: classifique o aparelho e o tipo de efluente.");
                if (p.DirecaoSaida.HasValue && (!EixoUnitario(p.DirecaoSaida.Value) || p.DirecaoSaida.Value.Z > 0.015))
                    throw new ArgumentException($"Peça {p.Id}: a direção informada não permite iniciar o ramal por gravidade.");
                if (p.Tipo == TipoPecaSanitaria.CaixaSifonada && (p.Entradas == null ||
                    p.Entradas.Any(e => e == null || !Medida.Finito(e.PontoMm) || !Medida.Positivo(e.DnMm) ||
                        (e.Direcao.HasValue && !EixoUnitario(e.Direcao.Value))) ||
                    p.Entradas.GroupBy(e => e.PontoMm).Any(g => g.Count() > 1)))
                    throw new ArgumentException($"Caixa {p.Id}: confira os conectores de entrada disponíveis.");
                if (p.Tipo == TipoPecaSanitaria.CaixaSifonada)
                {
                    if (p.DiametroCorpoMm.HasValue && !Medida.Positivo(p.DiametroCorpoMm.Value))
                        throw new ArgumentException($"Caixa {p.Id}: diâmetro de corpo inválido.");
                    if (p.FechoHidricoMm.HasValue && (!Medida.Finito(p.FechoHidricoMm.Value) || p.FechoHidricoMm.Value + 1e-7 < 50))
                        throw new ArgumentException($"Caixa {p.Id}: o fecho hídrico informado deve ter pelo menos 50 mm.");
                }
            }
            var pendencias = new List<string>
            {
                "Ligar as esperas de ventilação a uma rede ventilada dimensionada. Conferir altura de transbordamento, inspeção, interferências, espaço e famílias de conexões."
            };
            if (pecas.Any(p => !p.UhcInformada.HasValue && (p.Tipo == TipoPecaSanitaria.Lavatorio || p.Tipo == TipoPecaSanitaria.Chuveiro)))
                pendencias.Add("Sem carga informada, o estudo considera lavatório de uso geral (2 UHC) e chuveiro coletivo (4 UHC). Confirmar o uso.");
            if (pecas.Any(p => !p.UhcInformada.HasValue && (p.Tipo == TipoPecaSanitaria.RaloSeco ||
                p.Tipo == TipoPecaSanitaria.RaloSifonado || p.Tipo == TipoPecaSanitaria.CaixaSifonada)))
                pendencias.Add("Contribuição própria estimada em 2 UHC por ralo ou caixa para lavagem de piso. Confirmar o uso e as contribuições existentes.");
            if (pecas.Any(p => Rede(p) == TipoTrechoSanitario.Gordura))
                pendencias.Add("Encaminhar o ramal de cozinha à caixa de gordura apropriada. Confirmar capacidade e ventilação do destino.");
            if (pecas.Any(p => Rede(p) == TipoTrechoSanitario.Servico))
                pendencias.Add("O ramal de serviço segue independente. Conferir prumada, desconector e proteção contra retorno de espuma.");
            if (pecas.Any(p => p.Tipo == TipoPecaSanitaria.MaquinaLavarLouca || p.Tipo == TipoPecaSanitaria.MaquinaLavarRoupa))
                pendencias.Add("Conferir com o fabricante a descarga e o dimensionamento da ligação de cada máquina.");
            if (pecas.Count(p => p.Tipo == TipoPecaSanitaria.Bacia) > 1)
                pendencias.Add("Bacias em bateria: confirmar a posição do tubo de queda, a conexão das esperas de circuito e suplementares à coluna e o DN do circuito pelo comprimento total (tabela 2).");

            var (ligacoes, cargas, baseTrechos) = Encaminhar(pecas);
            if (ligacoes.Count > 0)
                pendencias.Add("Ligações às caixas usam as cotas das entradas identificadas no modelo. Conferir alinhamento das bocas e espaço para curvas nas famílias.");
            if (ligacoes.Any(l => string.IsNullOrWhiteSpace(l.Caixa.UnidadeAutonoma) || string.IsNullOrWhiteSpace(l.Fonte.UnidadeAutonoma)))
                pendencias.Add("Confirmar que as peças encaminhadas às caixas pertencem à mesma unidade autônoma. Falta identificação na seleção.");
            foreach (var caixa in pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada))
            {
                double carga = cargas[caixa];
                if (carga > MaximoUhcDaCaixa || DnRamal(carga, 40) > caixa.DnMm + TracadoRamal.ToleranciaDeDnMm)
                    throw new ArgumentException($"Caixa {caixa.Id}: a contribuição de {carga:0.##} UHC excede a capacidade prevista da caixa ou da sua saída.");
                int corpo = CorpoMinimo(carga);
                if (caixa.DiametroCorpoMm.HasValue && caixa.DiametroCorpoMm.Value + 1e-7 < corpo)
                    throw new ArgumentException($"Caixa {caixa.Id}: o corpo informado tem {caixa.DiametroCorpoMm:0.##} mm e a contribuição de {carga:0.##} UHC exige DN {corpo}.");
                if (!caixa.DiametroCorpoMm.HasValue)
                    pendencias.Add($"Caixa {caixa.Id}: verificar corpo mínimo DN {corpo} para {carga:0.##} UHC. A família não informou o diâmetro do corpo.");
                if (!caixa.FechoHidricoMm.HasValue)
                    pendencias.Add($"Caixa {caixa.Id}: verificar fecho hídrico de pelo menos 50 mm. A família não informou sua altura.");
            }
            var encaminhadas = new HashSet<PecaSanitaria>(ligacoes.Select(l => l.Fonte));
            // O ID identifica a peça no modelo. A referência geométrica da bateria vem das bocas.
            var saidas = pecas.Where(p => !encaminhadas.Contains(p))
                .OrderBy(p => p.Tipo).ThenByDescending(p => DnRamal(cargas[p], Diametro(p)))
                .ThenBy(p => p.SaidaMm.Z).ThenBy(p => p.SaidaMm.X).ThenBy(p => p.SaidaMm.Y).ToArray();
            if (saidas.Any(p => p.Tipo == TipoPecaSanitaria.Lavatorio || p.Tipo == TipoPecaSanitaria.PiaCozinha))
                pendencias.Add("Conferir sifão próprio nos lavatórios e pias encaminhados diretamente ao ramal.");
            if (saidas.Any(p => p.Tipo == TipoPecaSanitaria.MictorioValvula || p.Tipo == TipoPecaSanitaria.MictorioCaixa || p.Tipo == TipoPecaSanitaria.MictorioAutomatico))
                pendencias.Add("Conferir o desconector do mictório e o tipo de descarga indicado. O ramal individual segue ao esgoto primário.");
            if (pecas.Any(p => Diametro(p) > p.DnMm + TracadoRamal.ToleranciaDeDnMm))
                pendencias.Add("Há ramais com DN maior que a boca do aparelho. Conferir adaptadores na família e no catálogo.");
            if (saidas.Any(p => !p.DirecaoSaida.HasValue))
                pendencias.Add("Há saídas sem direção informada. Conferir a orientação das primeiras conexões.");

            var alternativas = new List<AlternativaSanitaria>();
            var recusas = new List<(int Lado, string Mensagem, double Deficit)>();
            var grupos = saidas.GroupBy(Rede).ToArray();
            var alvos = DestinoSanitario.Validar(destinos, grupos.Select(g => g.Key));
            if (alvos.Count == 0)
                pendencias.Insert(0, "Definir no modelo as cotas e os pontos reais de ligação a jusante. As extremidades desenhadas são propostas.");
            else
            {
                foreach (var rede in grupos.Where(g => alvos.All(d => d.Rede != g.Key)))
                    pendencias.Add($"O destino de {rede.Key} ainda é proposto.");
                pendencias.AddRange(alvos.Select(d => d.AvisoDeDeclividade).Where(aviso => aviso != null));
            }
            var sanitarios = grupos.FirstOrDefault(g => g.Key == TipoTrechoSanitario.Esgoto);
            var caixaNoPar=saidas.Length==2 && saidas.Any(p=>p.Tipo==TipoPecaSanitaria.Bacia) ?
                saidas.FirstOrDefault(p=>p.Tipo==TipoPecaSanitaria.CaixaSifonada) : null;
            bool parComDestino = caixaNoPar != null && alvos.Count == 1;
            var desenho = parComDestino ? DesenhoConferido(pecas, saidas, cargas, baseTrechos, alvos[0]) : null;
            if (parComDestino && SemQuedaEmLinhaReta(caixaNoPar, alvos[0]) is string semReta)
                return SemTuboIngreme(pecas, SoODesenho(desenho, alvos, pendencias, semReta));
            var referencias = sanitarios == null ? new[] { 0d } : EixosDaBateria(sanitarios.ToArray());
            bool orientar=rumo.HasValue && grupos.Any(g=>alvos.All(d=>d.Rede!=g.Key));
            if ((alvos.Count > 0 || orientar) && grupos.Length > 1)
                return GerarMultiRedeComDestinoOuRumo(pecas, grupos, saidas, cargas, baseTrechos, alvos, rumo, pendencias, cancelar);
            IEnumerable<(int Lado,bool Antecipar,bool Compactar,bool TeAposJoelho)> Lados()
            {
                yield return (1,false,false,false); yield return (-1,false,false,false);
                // A junção antecipada, a compacta e o tê depois do joelho rodam mesmo com rota achada: a reta do
                // Urbitá #39 só sai na compacta, e a escolha fica com a ordem das alternativas.
                if (!parComDestino) yield break;
                foreach(bool joelho in new[]{false,true})
                {
                    yield return (1,true,false,joelho); yield return (-1,true,false,joelho);
                    yield return (1,true,true,joelho); yield return (-1,true,true,joelho);
                }
            }
            // Fora das tentativas: a junção antecipada não lança e o motivo do destino tem precedência no lançamento.
            string recusaDaTomada=null;
            var memoriaChegadas = new MemoriaDeChegadas();
            foreach (var tentativa in Lados())
            {
                int lado=tentativa.Lado;
                string nome = "Ramal comum pelo lado " + (lado == 1 ? "A" : "B");
                var recusasDestino = new RecusasDeChegada(memoriaChegadas, tentativa.Compactar);
                try
                {
                    List<TrechoSanitario> melhor = null;
                    (int JuncoesInvertidas,int,double,int,double) custoMelhor=default;
                    var reservas = tentativa.Antecipar ? new ReservasDaJuncao() : null;
                    string ultimaRecusa=null;
                    void Avaliar(List<TrechoSanitario> candidata)
                    {
                        cancelar.ThrowIfCancellationRequested();
                        if (TemTrechoInvalido(candidata)) return;
                        var foraDaNorma=ConferirTomadas(candidata, pecas);
                        if(foraDaNorma!=null) { ultimaRecusa=recusaDaTomada=foraDaNorma; return; }
                        if (reservas != null)
                        {
                            reservas.Avaliar(candidata, caixaNoPar, saidas, alvos[0], recusasDestino);
                            return;
                        }
                        if(orientar && !TentarOrientarSaida(candidata,grupos[0].Key,rumo.Value)) return;
                        if (alvos.Count == 0 ? InterferenciaSanitaria.TemChoque(candidata) :
                            !LigarDestino(candidata, alvos[0], recusasDestino)) return;
                        var custo=CustoParaEscolha(candidata,saidas,orientar || parComDestino,orientar ? alvos : null);
                        if (melhor==null || custo.CompareTo(custoMelhor)<0) { melhor=candidata; custoMelhor=custo; }
                    }
                    if (orientar)
                        foreach (var direta in SaidasOrientadas(saidas, cargas, baseTrechos, grupos[0].Key, lado,
                            rumo.Value, SaidaDireta, motivo => ultimaRecusa = motivo))
                            Avaliar(direta);
                    if (!tentativa.Antecipar)
                        foreach (var (referencia, compacto, giro) in VariantesDaBateria(referencias))
                        {
                            var trechos = new List<TrechoSanitario>(baseTrechos);
                            try
                            {
                                foreach (var grupo in grupos)
                                    TracarGrupo(grupo.ToArray(), cargas, lado, giro, grupo.Key, trechos, compacto,
                                        grupo.Key == TipoTrechoSanitario.Esgoto ? referencia : null, emPlanta: orientar);
                            }
                            catch (ArgumentException e) { ultimaRecusa = e.Message; continue; }
                            Avaliar(trechos);
                        }
                    if (sanitarios!=null)
                        foreach(var compacta in RotasDaCaixa(sanitarios.ToArray(),cargas,lado,alvos.FirstOrDefault(d=>d.Rede==TipoTrechoSanitario.Esgoto),tentativa.Antecipar,tentativa.Compactar,tentativa.TeAposJoelho))
                        {
                            var completa=new List<TrechoSanitario>(baseTrechos);
                            completa.AddRange(compacta);
                            try { foreach(var grupo in grupos.Where(g=>g!=sanitarios)) TracarGrupo(grupo.ToArray(),cargas,lado,0,grupo.Key,completa); }
                            catch(ArgumentException e) { ultimaRecusa=e.Message; continue; }
                            Avaliar(completa);
                        }
                    if(orientar && (melhor==null || custoMelhor.JuncoesInvertidas>0))
                        foreach (var candidata in SaidasOrientadas(saidas, cargas, baseTrechos, grupos[0].Key, lado,
                            rumo.Value, SaidasProlongadas))
                            Avaliar(candidata);
                    if (reservas != null)
                    {
                        if (reservas.TemAlternativas)
                        {
                            recusas.RemoveAll(r => r.Lado == lado);
                            alternativas.AddRange(reservas.Alternativas(nome, alvos, pendencias));
                        }
                        continue;
                    }
                    if (melhor == null) throw new ArgumentException(recusasDestino.Motivo ?? ultimaRecusa ?? "As tubulações propostas interferem entre si.");
                    alternativas.Add(new AlternativaSanitaria(nome, melhor, pendencias) { DestinosAtendidos = alvos });
                }
                catch (ArgumentException e)
                {
                    recusas.Add((lado, nome + " — " + e.Message, recusasDestino.MenorDeficit));
                }
            }
            if (alternativas.Count == 0) return SemTuboIngreme(pecas, SoODesenho(desenho, alvos, pendencias, ComRecusaDaTomada(
                (alvos.Count>0 ? "Nenhuma das rotas avaliadas chegou a todos os destinos selecionados. " : "")+
                string.Join(" ",recusas.OrderBy(r => r.Deficit).Select(r => r.Mensagem))+
                (parComDestino ? MargemDaCaixa(caixaNoPar,alvos[0]) : ""),recusaDaTomada)));
            if (parComDestino && alternativas.Count == 2)
                TestarAproximacaoMaisLonga(alternativas, saidas, alvos[0], pendencias);
            pendencias.AddRange(recusas.Select(r => r.Mensagem));
            AcrescentarDesenho(alternativas, desenho, alvos.FirstOrDefault(), pendencias);
            return SemTuboIngreme(pecas, alternativas);
        }

        private static bool TemTrechoInvalido(List<TrechoSanitario> trechos)
        {
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                var inicio = t.InicioMm;
                var fim = t.FimMm;
                if (!Medida.Finito(inicio) || !Medida.Finito(fim) ||
                    MesmasCoordenadas(inicio, fim) || !Medida.Finito(Medida.Comprimento(inicio, fim))) return true;
            }
            return false;
        }

        // Ponto.Equals no .NET Framework distingue +0 de -0. Comparar os bits evita alocar os dois pontos.
        private static bool MesmasCoordenadas(Ponto a, Ponto b) =>
            BitConverter.DoubleToInt64Bits(a.X) == BitConverter.DoubleToInt64Bits(b.X) &&
            BitConverter.DoubleToInt64Bits(a.Y) == BitConverter.DoubleToInt64Bits(b.Y) &&
            BitConverter.DoubleToInt64Bits(a.Z) == BitConverter.DoubleToInt64Bits(b.Z);

        private static string SemQuedaEmLinhaReta(PecaSanitaria caixa, DestinoSanitario d)
        {
            if (d.DnMm < 100) return null;
            // O coletor DN 100 tem o menor declive desta rede. A reta em planta fornece um
            // limite inferior mesmo que toda a rota, incluindo o ramal da caixa, fosse DN 100.
            double falta=Medida.Horizontal(caixa.SaidaMm,d.PontoMm)*DeclividadeRamal.MinimoUsual(100)/100
                -(caixa.SaidaMm.Z-d.PontoMm.Z);
            return falta<=0.01 ? null : $"Nenhuma das rotas avaliadas chegou a todos os destinos selecionados. "+
                $"Destino {d.ElementoId}, boca {d.ConectorId} ({d.Rede}): falta queda mesmo em linha reta a 1%. "+
                $"Déficit mínimo aproximado de {falta:0.##} mm.";
        }

        private static bool EixoUnitario(Ponto v) => Medida.Finito(v) && Math.Abs(Medida.ProdutoEscalar(v, v) - 1) < 0.001;

        private static string MargemDaCaixa(PecaSanitaria caixa,DestinoSanitario d)
        {
            if(!caixa.DirecaoSaida.HasValue || Math.Abs(caixa.DirecaoSaida.Value.Z)>.03 ||
                Math.Abs(caixa.DnMm-50)>1 || Math.Abs(d.DnMm-100)>1 || Math.Abs(d.DirecaoExterna.Z)>.1) return "";
            var v=caixa.DirecaoSaida.Value;
            double azimute=Math.Atan2(v.Y,v.X), inicial=100;
            double dx=d.PontoMm.X-caixa.SaidaMm.X-inicial*Math.Cos(azimute);
            double dy=d.PontoMm.Y-caixa.SaidaMm.Y-inicial*Math.Sin(azimute);
            // Qualquer eixo de catálogo (com até meio grau de acomodação) projeta no máximo
            // cos(22,5°–0,5°) na bissetriz do octante. O limite otimista ignora todas as bolsas.
            double passo=Math.PI/4, bissetriz=azimute+passo/2;
            bissetriz+=passo*Math.Round((Math.Atan2(dy,dx)-bissetriz)/passo);
            double projecao=dx*Math.Cos(bissetriz)+dy*Math.Sin(bissetriz);
            double percurso=Math.Max(Math.Sqrt(dx*dx+dy*dy),projecao/Math.Cos(passo/2-Math.PI/360));
            double saldo=caixa.SaidaMm.Z-d.PontoMm.Z-inicial*.02-percurso*.01;
            if(saldo>2) return "";
            string numero=Math.Abs(saldo).ToString("0.##",System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            string margem=saldo<0 ? $"faltam pelo menos {numero} mm" : $"sobram no máximo {numero} mm";
            return $" Reservando 100 mm iniciais de DN 50 a 2% na saída da caixa e idealizando o restante como DN 100 a 1% nos rumos de 45°, {margem} de queda nos eixos. O encaixe físico depende das cotas das faces das conexões.";
        }

        private sealed class Braco
        {
            public PecaSanitaria Peca;
            public List<Ponto> Pontos;
            public double Lateral, Estacao, Comprimento, Desnivel;
            public int Dn;
            public Ponto InicioDiagonal => Pontos[Pontos.Count - 1];
        }

        private static List<Ponto> InicioDoBraco(PecaSanitaria p, int dn, double rumo,bool emPlanta,int reservaEmDn)
        {
            var pontos = new List<Ponto> { p.SaidaMm };
            if (!p.DirecaoSaida.HasValue) return pontos;
            var eixo = p.DirecaoSaida.Value;
            if (p.SaidaVertical)
            {
                pontos.Add(new Ponto(p.SaidaMm.X, p.SaidaMm.Y, p.SaidaMm.Z - 2 * dn));
                return pontos;
            }
            if (eixo.Z < -DeclividadeRamal.MinimoUsual(dn) / 100)
                pontos.Add(new Ponto(p.SaidaMm.X + 2 * dn * eixo.X, p.SaidaMm.Y + 2 * dn * eixo.Y, p.SaidaMm.Z + 2 * dn * eixo.Z));
            double angulo = Math.Atan2(eixo.Y, eixo.X);
            double diferenca = Math.Atan2(Math.Sin(rumo - angulo), Math.Cos(rumo - angulo));
            int oitavos = (int)Math.Round(diferenca / (Math.PI / 4));
            bool gradesDistintas = Math.Abs(diferenca - oitavos * (Math.PI / 4)) > Math.PI / 720;
            if(emPlanta && (gradesDistintas || Math.Abs(oitavos)>3))
                throw new ArgumentException($"Peça {p.Id}: a boca exige outro eixo para chegar ao coletor sem retorno ou desvio vertical.");
            int segmentos = gradesDistintas ? 1 : Math.Max(1, Math.Abs(oitavos));
            for (int i = 0; i < segmentos; i++)
            {
                double atual = angulo + Math.Sign(oitavos) * i * (Math.PI / 4);
                var a = pontos[pontos.Count - 1];
                pontos.Add(Avancar(a, Math.Cos(atual), Math.Sin(atual), (i==0 ? reservaEmDn : 2) * dn, DeclividadeRamal.MinimoUsual(dn)));
            }
            // Conectores com rotações incompatíveis não se encontram só com curvas de 45° no mesmo plano.
            // Duas curvas para a vertical permitem girar o azimute respeitando a direção da boca real.
            if (gradesDistintas)
            {
                var a = pontos[pontos.Count - 1];
                pontos.Add(new Ponto(a.X, a.Y, a.Z - 3 * dn));
            }
            return pontos;
        }

        private static Ponto Avancar(Ponto a, double ux, double uy, double mm, double quedaPercentual) =>
            new Ponto(a.X + ux * mm, a.Y + uy * mm, a.Z - mm * quedaPercentual / 100);

        private static double[] EixosDaBateria(PecaSanitaria[] pecas)
        {
            var eixos = new List<double>();
            void Incluir(double angulo)
            {
                // Cada eixo já será ensaiado nos oito rumos. Duas bocas a k × 45° compartilham a grade.
                if (!eixos.Any(a => Math.Abs(Math.Sin(4 * (a - angulo))) < 1e-7)) eixos.Add(angulo);
            }
            foreach (var p in pecas)
                if (p.DirecaoSaida is Ponto boca && !p.SaidaVertical) Incluir(Math.Atan2(boca.Y, boca.X));
            if (eixos.Count == 0)
            {
                // Uma bateria só de saídas verticais usa o alinhamento entre aparelhos.
                // Ensaiar também os eixos do modelo preserva alternativas onde falta orientação de família.
                double maior = 0, rumo = 0;
                for (int i = 0; i < pecas.Length; i++)
                for (int j = i + 1; j < pecas.Length; j++)
                {
                    var a = pecas[i].SaidaMm;
                    var b = pecas[j].SaidaMm;
                    double d = Medida.Horizontal(a, b);
                    if (d <= maior + Medida.Epsilon) continue;
                    maior = d;
                    rumo = Math.Atan2(b.Y - a.Y, b.X - a.X);
                }
                if (maior > Medida.Epsilon) Incluir(rumo);
                Incluir(0);
            }
            return eixos.ToArray();
        }

        private static void TracarGrupo(PecaSanitaria[] grupo, Dictionary<PecaSanitaria, double> cargas,
            int lado, int giro, TipoTrechoSanitario tipo, List<TrechoSanitario> trechos,bool compacto=false,
            double? referencia=null,bool fixarEixo=false,bool emPlanta=false,int reservaEmDn=ReservaPadraoEmDn)
        {
            var origem = grupo[0].SaidaMm;
            double eixo = referencia.GetValueOrDefault();
            if (!referencia.HasValue)
            {
                double largura = grupo.Max(p => p.SaidaMm.X) - grupo.Min(p => p.SaidaMm.X);
                double altura = grupo.Max(p => p.SaidaMm.Y) - grupo.Min(p => p.SaidaMm.Y);
                eixo = largura >= altura ? 0 : Math.PI / 2;
                var direcao = grupo.Where(p => !p.SaidaVertical).Select(p => p.DirecaoSaida).FirstOrDefault(d => d.HasValue);
                if (direcao.HasValue)
                {
                    double origemAngular = Math.Atan2(direcao.Value.Y, direcao.Value.X);
                    eixo = origemAngular + Math.Round((eixo - origemAngular) / (Math.PI / 4)) * Math.PI / 4;
                }
            }
            if (tipo == TipoTrechoSanitario.Gordura) lado = -lado;
            double ux = 0, uy = 0, vx = 0, vy = 0, linha = 0;
            Braco[] bracos = null;
            // Avaliar os dois sentidos do coletor. A primeira estação ainda prioriza a entrada principal de maior DN.
            double rumoBase = eixo + giro * Math.PI / 180;
            Braco[] reserva = null;
            (double Ux, double Uy, double Vx, double Vy, double Linha) eixoReserva = default;
            foreach (int ajuste in fixarEixo ? SemGiro : GirosDaBateria)
            {
                double rumo = rumoBase + ajuste * Math.PI / 180;
                ux = Math.Cos(rumo); uy = Math.Sin(rumo); vx = -uy * lado; vy = ux * lado;
                bracos = grupo.Select(p =>
                {
                    int dn = DnRamal(cargas[p], Diametro(p));
                    var b = new Braco { Peca = p, Dn = dn, Pontos = InicioDoBraco(p, dn, Math.Atan2(uy + vy, ux + vx),emPlanta,reservaEmDn) };
                    var a = b.InicioDiagonal;
                    b.Lateral = (a.X - origem.X) * vx + (a.Y - origem.Y) * vy;
                    b.Estacao = (a.X - origem.X) * ux + (a.Y - origem.Y) * uy;
                    return b;
                }).ToArray();
                double afastamento = tipo == TipoTrechoSanitario.Esgoto ? 1000 : tipo == TipoTrechoSanitario.Gordura ? 1400 : 1800;
                if (compacto) afastamento=5*bracos.Max(b=>b.Dn);
                linha = bracos.Max(b => b.Lateral) + afastamento;
                foreach (var b in bracos)
                {
                    double distancia = linha - b.Lateral;
                    b.Estacao += distancia;
                    b.Comprimento = Math.Sqrt(2) * distancia;
                }
                Array.Sort(bracos, (a, b) => a.Estacao.CompareTo(b.Estacao));
                if (bracos.Skip(1).Select((b, i) => b.Estacao - bracos[i].Estacao).All(d => d >= 200))
                {
                    if (bracos[0].Dn == bracos.Max(b => b.Dn)) break;
                    if (reserva == null) { reserva = bracos; eixoReserva = (ux, uy, vx, vy, linha); }
                }
                bracos = null;
            }
            if (bracos == null && reserva != null)
            {
                bracos = reserva;
                (ux, uy, vx, vy, linha) = eixoReserva;
            }
            if (bracos == null) throw new ArgumentException("Espaço insuficiente para distribuir as junções do ramal. Selecione outro grupo de aparelhos.");
            double carga = 0, desnivel = 0;
            int dnComum = 40;
            double cotaInicial = double.PositiveInfinity;
            for (int i = 0; i < bracos.Length; i++)
            {
                var b = bracos[i];
                b.Desnivel = desnivel;
                cotaInicial = Math.Min(cotaInicial, b.InicioDiagonal.Z - b.Comprimento * DeclividadeRamal.MinimoUsual(b.Dn) / 100 + desnivel);
                carga += cargas[b.Peca];
                dnComum = DnRamal(carga, Math.Max(dnComum, b.Dn));
                if (i + 1 < bracos.Length)
                    desnivel += (bracos[i + 1].Estacao - b.Estacao) * DeclividadeRamal.MinimoUsual(dnComum) / 100;
            }
            double Sobra(Braco b) => b.InicioDiagonal.Z - b.Comprimento * DeclividadeRamal.MinimoUsual(b.Dn) / 100 +
                b.Desnivel - cotaInicial;
            // Um pequeno desnível não pode virar um ângulo livre no último tubo que entra no Y.
            // Reservar comprimento para as bolsas dos dois joelhos verticais de uma saída horizontal.
            if (bracos.Any(b => !b.Peca.SaidaVertical && Sobra(b) > 1e-6 && Sobra(b) < 3 * b.Dn))
                cotaInicial -= 3 * bracos.Max(b => b.Dn);
            Ponto Juncao(Braco b) => new Ponto(origem.X + b.Estacao * ux + linha * vx,
                origem.Y + b.Estacao * uy + linha * vy, cotaInicial - b.Desnivel);
            carga = 0; dnComum = 40;
            int[] bacias = Enumerable.Range(0, bracos.Length).Where(i => bracos[i].Peca.Tipo == TipoPecaSanitaria.Bacia).ToArray();
            var tomadasCircuito = new HashSet<int>();
            if (bacias.Length > 1)
            {
                tomadasCircuito.Add(bacias[0]); // Entre as duas bacias mais distantes do destino proposto.
                for (int n = bacias.Length - 8; n > 0; n -= 8) tomadasCircuito.Add(bacias[n]);
                if (bacias.Length > 3) tomadasCircuito.Add(bacias[bacias.Length - 1]); // Admite descarga de pavimentos superiores.
            }
            double dx = (ux + vx) / Math.Sqrt(2), dy = (uy + vy) / Math.Sqrt(2);
            for (int i = 0; i < bracos.Length; i++)
            {
                var b = bracos[i];
                var ramal = b.Pontos;
                var juncao = Juncao(b);
                double declive = DeclividadeRamal.MinimoUsual(b.Dn);
                double ateTomada = 3 * b.Dn;
                double sobra = Sobra(b);
                if (b.Peca.SaidaVertical && sobra > 1e-6 &&
                    Medida.Comprimento(ramal[0],ramal[1]) + sobra + ateTomada * Math.Sqrt(1 + declive*declive / 10000) <=
                    DistanciaVentilada(b.Dn))
                {
                    var a = ramal[1];
                    ramal[1] = new Ponto(a.X, a.Y, a.Z - sobra);
                }
                // A distância da tomada (2 DN e tabela 1) é conferida na rede pronta, por ConferirTomadas.
                var tomada = Avancar(b.InicioDiagonal, dx, dy, ateTomada, declive);
                ramal.Add(tomada);
                // Absorver a diferença entre a cota real e o ramal comum depois da tomada; preservar o último trecho a 45°.
                var alto = Avancar(tomada, dx, dy, 2 * b.Dn, declive);
                ramal.Add(alto);
                double zBaixo = juncao.Z + (b.Comprimento - ateTomada - 2 * b.Dn) * declive / 100;
                if (alto.Z - zBaixo >= 2 * b.Dn) ramal.Add(new Ponto(alto.X, alto.Y, zBaixo));
                ramal.Add(juncao);
                for (int j = 1; j < ramal.Count; j++)
                    trechos.Add(new TrechoSanitario(ramal[j - 1], ramal[j], b.Dn, cargas[b.Peca], tipo, b.Peca.Id));

                bool comBacia = b.Peca.Tipo == TipoPecaSanitaria.Bacia;
                double uhc = cargas[b.Peca];
                if (uhc > (comBacia ? MaximoUhcComBacia : MaximoUhcSemBacia))
                    throw new ArgumentException($"Peça {b.Peca.Id}: ramal de ventilação fora da faixa da tabela 8.");
                int dnVent = DnVentilacao(uhc, comBacia);
                Ventilar(tomada, -dy, dx, dnVent, uhc, b.Peca.Id, trechos);

                carga += uhc;
                dnComum = DnRamal(carga, Math.Max(dnComum, b.Dn));
                var fim = i + 1 < bracos.Length ? Juncao(bracos[i + 1]) :
                    Avancar(juncao, ux, uy, 600, DeclividadeRamal.MinimoUsual(dnComum));
                if (tomadasCircuito.Contains(i))
                {
                    var circuito = new Ponto((juncao.X + fim.X) / 2, (juncao.Y + fim.Y) / 2, (juncao.Z + fim.Z) / 2);
                    trechos.Add(new TrechoSanitario(juncao, circuito, dnComum, carga, tipo, null));
                    Ventilar(circuito, vx, vy, i == bacias[0] ? 100 : 50, grupo.Sum(p => cargas[p]), null, trechos);
                    juncao = circuito;
                }
                trechos.Add(new TrechoSanitario(juncao, fim, dnComum, carga, tipo, null));
            }
        }

        private static TrechoSanitario Ventilar(Ponto tomada, double ux, double uy, int dn, double uhc, int? id,
            List<TrechoSanitario> trechos)
        {
            var cotovelo = Avancar(tomada, ux, uy, 250, -100);
            var espera = new Ponto(cotovelo.X, cotovelo.Y, cotovelo.Z + 400);
            var saidaDoTe = new TrechoSanitario(tomada, cotovelo, dn, uhc, TipoTrechoSanitario.Ventilacao, id);
            trechos.Add(saidaDoTe);
            trechos.Add(new TrechoSanitario(cotovelo, espera, dn, uhc, TipoTrechoSanitario.Ventilacao, id));
            return saidaDoTe;
        }
    }
}
