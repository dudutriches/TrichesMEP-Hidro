using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Traçados preliminares dos eixos, em mm. A seleção contém as saídas e as entradas livres efetivamente lidas.</summary>
    public static partial class PlanejadorSanitario
    {
        private static readonly int[] Diametros = { 40, 50, 75, 100 };
        private static readonly int[] CapacidadeRamal = { 3, 6, 20, 160 }; // NBR 8160:1999, tabela 5.
        private static readonly int[] DistanciaVentilada = { 1000, 1200, 1800, 2400 }; // Tabela 1, mm.

        public static IReadOnlyList<AlternativaSanitaria> Gerar(IReadOnlyList<PecaSanitaria> pecas)
        {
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
                "Definir no modelo as cotas e os pontos reais de ligação a jusante. As extremidades desenhadas são propostas.",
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

            var ligacoes = LigarEntradas(pecas);
            var baseTrechos = new List<TrechoSanitario>();
            var cargas = pecas.ToDictionary(p => p, Carga);
            foreach (var ligacao in ligacoes)
            {
                var fonte = ligacao.Fonte;
                cargas[ligacao.Caixa] += cargas[fonte];
                int dn = Diametro(fonte);
                var caminho = ligacao.Caminho;
                for (int i = 1; i < caminho.Count; i++)
                    baseTrechos.Add(new TrechoSanitario(caminho[i - 1], caminho[i], dn, cargas[fonte], TipoTrechoSanitario.Esgoto, fonte.Id));
            }
            if (ligacoes.Count > 0)
                pendencias.Add("Ligações às caixas usam as cotas reais das entradas livres. Conferir alinhamento das bocas e espaço para curvas nas famílias.");
            if (ligacoes.Any(l => string.IsNullOrWhiteSpace(l.Caixa.UnidadeAutonoma) || string.IsNullOrWhiteSpace(l.Fonte.UnidadeAutonoma)))
                pendencias.Add("Confirmar que as peças encaminhadas às caixas pertencem à mesma unidade autônoma. Falta identificação na seleção.");
            foreach (var caixa in pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada))
            {
                double carga = cargas[caixa];
                if (carga > 15 || DnRamal(carga, 40) > caixa.DnMm + TracadoRamal.ToleranciaDeDnMm)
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
            var saidas = pecas.Where(p => !encaminhadas.Contains(p)).OrderBy(p => p.Id).ToArray();
            if (saidas.Any(p => p.Tipo == TipoPecaSanitaria.Lavatorio || p.Tipo == TipoPecaSanitaria.PiaCozinha))
                pendencias.Add("Conferir sifão próprio nos lavatórios e pias encaminhados diretamente ao ramal.");
            if (saidas.Any(p => p.Tipo == TipoPecaSanitaria.MictorioValvula || p.Tipo == TipoPecaSanitaria.MictorioCaixa || p.Tipo == TipoPecaSanitaria.MictorioAutomatico))
                pendencias.Add("Conferir o desconector do mictório e o tipo de descarga indicado. O ramal individual segue ao esgoto primário.");
            if (pecas.Any(p => Diametro(p) > p.DnMm + TracadoRamal.ToleranciaDeDnMm))
                pendencias.Add("Há ramais com DN maior que a boca do aparelho. Conferir adaptadores na família e no catálogo.");
            if (saidas.Any(p => !p.DirecaoSaida.HasValue))
                pendencias.Add("Há saídas sem direção informada. Conferir a orientação das primeiras conexões.");

            var alternativas = new List<AlternativaSanitaria>();
            var recusas = new List<string>();
            foreach (int lado in new[] { 1, -1 })
            {
                string nome = "Ramal comum pelo lado " + (lado == 1 ? "A" : "B");
                try
                {
                    List<TrechoSanitario> melhor = null;
                    var grupos=saidas.GroupBy(Rede).ToArray();
                    (int Desvios,int CurvasCaixa,int CurvasTotais,double Comprimento) custoMelhor=default;
                    void Avaliar(List<TrechoSanitario> candidata)
                    {
                        if (candidata.Any(t=>!Medida.Finito(t.InicioMm) || !Medida.Finito(t.FimMm) ||
                            t.InicioMm.Equals(t.FimMm) || !Medida.Finito(Comprimento(t.InicioMm,t.FimMm)))) return;
                        if (InterferenciaSanitaria.TemChoque(candidata)) return;
                        var custo=CustoDeRota(candidata,saidas);
                        if (melhor==null || custo.CompareTo(custoMelhor)<0) { melhor=candidata; custoMelhor=custo; }
                    }
                    string ultimaRecusa=null;
                    foreach (bool compacto in new[]{true,false})
                    foreach (int giro in new[] { 0, 45, -45, 90, -90, 135, -135, 180 })
                    {
                        var trechos=new List<TrechoSanitario>(baseTrechos);
                        try { foreach (var grupo in grupos) TracarGrupo(grupo.ToArray(), cargas, lado, giro, grupo.Key, trechos,compacto); }
                        catch(ArgumentException e) { ultimaRecusa=e.Message; continue; }
                        Avaliar(trechos);
                    }
                    var sanitarios=grupos.FirstOrDefault(g=>g.Key==TipoTrechoSanitario.Esgoto);
                    if (sanitarios!=null)
                        foreach(var compacta in RotasDaCaixa(sanitarios.ToArray(),cargas,lado))
                        {
                            var completa=new List<TrechoSanitario>(baseTrechos);
                            completa.AddRange(compacta);
                            try { foreach(var grupo in grupos.Where(g=>g!=sanitarios)) TracarGrupo(grupo.ToArray(),cargas,lado,0,grupo.Key,completa); }
                            catch(ArgumentException e) { ultimaRecusa=e.Message; continue; }
                            Avaliar(completa);
                        }
                    if (melhor == null) throw new ArgumentException(ultimaRecusa??"As tubulações propostas interferem entre si.");
                    alternativas.Add(new AlternativaSanitaria(nome, melhor, pendencias));
                }
                catch (ArgumentException e) { recusas.Add(nome + " — " + e.Message); }
            }
            if (alternativas.Count == 0) throw new ArgumentException(string.Join(" ", recusas));
            pendencias.AddRange(recusas);
            return alternativas.AsReadOnly();
        }

        private static bool EixoUnitario(Ponto v) => Medida.Finito(v) && Math.Abs(v.X * v.X + v.Y * v.Y + v.Z * v.Z - 1) < 0.001;

        private static double Carga(PecaSanitaria p)
        {
            double minimo;
            switch (p.Tipo) // Tabela 3; estimativas de lavagem de piso são discriminadas na prévia.
            {
                case TipoPecaSanitaria.MictorioValvula:
                case TipoPecaSanitaria.Bacia: minimo = 6; break;
                case TipoPecaSanitaria.MictorioCaixa: minimo = 5; break;
                case TipoPecaSanitaria.MictorioAutomatico:
                case TipoPecaSanitaria.MaquinaLavarLouca: minimo = 2; break;
                case TipoPecaSanitaria.PiaCozinha:
                case TipoPecaSanitaria.Tanque:
                case TipoPecaSanitaria.MaquinaLavarRoupa: minimo = 3; break;
                case TipoPecaSanitaria.Chuveiro: minimo = p.UhcInformada.HasValue ? 2 : 4; break;
                case TipoPecaSanitaria.Lavatorio: minimo = p.UhcInformada.HasValue ? 1 : 2; break;
                default: return p.UhcInformada ?? 2;
            }
            return Math.Max(minimo, p.UhcInformada.GetValueOrDefault());
        }

        private static TipoTrechoSanitario Rede(PecaSanitaria p)
        {
            if (p.Tipo == TipoPecaSanitaria.PiaCozinha || p.Tipo == TipoPecaSanitaria.MaquinaLavarLouca) return TipoTrechoSanitario.Gordura;
            if (p.Tipo == TipoPecaSanitaria.Tanque || p.Tipo == TipoPecaSanitaria.MaquinaLavarRoupa) return TipoTrechoSanitario.Servico;
            return TipoTrechoSanitario.Esgoto;
        }

        private static int Diametro(PecaSanitaria p)
        {
            int minimo = p.Tipo == TipoPecaSanitaria.Bacia ? 100 : p.Tipo == TipoPecaSanitaria.MictorioValvula ? 75 :
                Rede(p) == TipoTrechoSanitario.Gordura || p.Tipo == TipoPecaSanitaria.MaquinaLavarRoupa || p.Tipo == TipoPecaSanitaria.MictorioCaixa ? 50 : 40;
            return DnRamal(0, Math.Max(minimo, p.DnMm));
        }

        private static int DnRamal(double carga, double minimo)
        {
            for (int i = 0; i < Diametros.Length; i++)
                if (carga <= CapacidadeRamal[i] && Diametros[i] + TracadoRamal.ToleranciaDeDnMm >= minimo) return Diametros[i];
            throw new ArgumentException("A contribuição ou o diâmetro excede o intervalo de ramais previsto na tabela 5 da NBR 8160.");
        }

        private static bool PrecisaDeCaixa(PecaSanitaria p) =>
            p.Tipo == TipoPecaSanitaria.Chuveiro || p.Tipo == TipoPecaSanitaria.RaloSeco;

        // ABNT NBR 8160:1999, 5.1.1.2. O DN do corpo é independente do DN da saída.
        private static int CorpoMinimo(double carga) => carga <= 6 ? 100 : carga <= 10 ? 125 : 150;

        private sealed class Ligacao
        {
            internal PecaSanitaria Fonte, Caixa;
            internal EntradaCaixaSanitaria Entrada;
            internal List<Ponto> Caminho;
        }

        private static IReadOnlyList<Ligacao> LigarEntradas(IReadOnlyList<PecaSanitaria> pecas)
        {
            var caixas = pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).OrderBy(p => p.Id).ToArray();
            var aparelhos = pecas.Where(p => PrecisaDeCaixa(p) || p.Tipo == TipoPecaSanitaria.Lavatorio)
                .OrderByDescending(PrecisaDeCaixa).ThenBy(p => p.Id).ToArray();
            var candidatas = aparelhos.ToDictionary(p => p, p =>
                (from caixa in caixas
                 from entrada in caixa.Entradas
                 let dn = Diametro(p)
                 where string.IsNullOrWhiteSpace(caixa.UnidadeAutonoma) || string.IsNullOrWhiteSpace(p.UnidadeAutonoma) ||
                    string.Equals(caixa.UnidadeAutonoma.Trim(), p.UnidadeAutonoma.Trim(), StringComparison.OrdinalIgnoreCase)
                 where entrada.DnMm + TracadoRamal.ToleranciaDeDnMm >= dn
                 let rota = LigacaoCaixaSanitaria.Calcular(p, entrada, dn)
                 where rota != null
                 orderby RotaRamal.Horizontal(p.SaidaMm, entrada.PontoMm), caixa.Id, entrada.PontoMm.X, entrada.PontoMm.Y, entrada.PontoMm.Z
                 select new Ligacao { Fonte = p, Caixa = caixa, Entrada = entrada, Caminho = rota }).ToList());
            var ocupadas = new Dictionary<EntradaCaixaSanitaria, Ligacao>();
            var cargas = caixas.ToDictionary(c => c, Carga);
            // Aumenta o pareamento para que uma peça com duas entradas alcançáveis não reserve a única de outra.
            bool Reservar(PecaSanitaria p, HashSet<EntradaCaixaSanitaria> visitadas)
            {
                foreach (var l in candidatas[p])
                {
                    if (visitadas.Contains(l.Entrada)) continue;
                    ocupadas.TryGetValue(l.Entrada, out var outra);
                    double anterior = cargas[l.Caixa];
                    double carga = anterior + Carga(p) - (outra == null ? 0 : Carga(outra.Fonte));
                    if (carga > 15 || DnRamal(carga, 40) > l.Caixa.DnMm + TracadoRamal.ToleranciaDeDnMm ||
                        (l.Caixa.DiametroCorpoMm.HasValue && l.Caixa.DiametroCorpoMm.Value + 1e-7 < CorpoMinimo(carga))) continue;
                    visitadas.Add(l.Entrada);
                    cargas[l.Caixa] = carga;
                    ocupadas[l.Entrada] = l;
                    if (outra == null || Reservar(outra.Fonte, visitadas)) return true;
                    ocupadas[l.Entrada] = outra;
                    cargas[l.Caixa] = anterior;
                }
                return false;
            }
            foreach (var p in aparelhos)
                if (!Reservar(p, new HashSet<EntradaCaixaSanitaria>()) && PrecisaDeCaixa(p))
                    throw new ArgumentException($"Peça {p.Id}: selecione uma caixa sifonada da mesma unidade autônoma com capacidade e entrada livre de diâmetro, orientação e cota compatíveis.");
            return ocupadas.Values.OrderBy(l => l.Fonte.Id).ToArray();
        }

        private sealed class Braco
        {
            public PecaSanitaria Peca;
            public List<Ponto> Pontos;
            public double Lateral, Estacao, Comprimento, Desnivel;
            public int Dn;
            public Ponto InicioDiagonal => Pontos[Pontos.Count - 1];
        }

        private static List<Ponto> InicioDoBraco(PecaSanitaria p, int dn, double rumo)
        {
            var pontos = new List<Ponto> { p.SaidaMm };
            if (!p.DirecaoSaida.HasValue) return pontos;
            var eixo = p.DirecaoSaida.Value;
            if (eixo.Z < -0.999999)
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
            int segmentos = gradesDistintas ? 1 : Math.Max(1, Math.Abs(oitavos));
            for (int i = 0; i < segmentos; i++)
            {
                double atual = angulo + Math.Sign(oitavos) * i * (Math.PI / 4);
                var a = pontos[pontos.Count - 1];
                pontos.Add(Avancar(a, Math.Cos(atual), Math.Sin(atual), 2 * dn, DeclividadeRamal.MinimoUsual(dn)));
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

        private static void TracarGrupo(PecaSanitaria[] grupo, Dictionary<PecaSanitaria, double> cargas,
            int lado, int giro, TipoTrechoSanitario tipo, List<TrechoSanitario> trechos,bool compacto=false)
        {
            var origem = grupo[0].SaidaMm;
            double largura = grupo.Max(p => p.SaidaMm.X) - grupo.Min(p => p.SaidaMm.X);
            double altura = grupo.Max(p => p.SaidaMm.Y) - grupo.Min(p => p.SaidaMm.Y);
            double eixo = largura >= altura ? 0 : Math.PI / 2;
            var direcao = grupo.Select(p => p.DirecaoSaida).FirstOrDefault(d => d.HasValue && d.Value.Z > -0.999999);
            if (direcao.HasValue)
            {
                double origemAngular = Math.Atan2(direcao.Value.Y, direcao.Value.X);
                eixo = origemAngular + Math.Round((eixo - origemAngular) / (Math.PI / 4)) * Math.PI / 4;
            }
            if (tipo == TipoTrechoSanitario.Gordura) lado = -lado;
            double ux = 0, uy = 0, vx = 0, vy = 0, linha = 0;
            Braco[] bracos = null;
            // Dar ao maior DN a entrada principal da junção, para a peça menor derivar no corpo do coletor.
            var maior = grupo.OrderByDescending(p => DnRamal(cargas[p], Diametro(p))).First();
            var menor = grupo.OrderBy(p => DnRamal(cargas[p], Diametro(p))).First();
            double rumoBase = eixo + giro * Math.PI / 180;
            if (maior.Id != menor.Id && (menor.SaidaMm.X - maior.SaidaMm.X) * Math.Cos(rumoBase) +
                (menor.SaidaMm.Y - maior.SaidaMm.Y) * Math.Sin(rumoBase) < 0) rumoBase += Math.PI;
            Braco[] reserva = null;
            (double Ux, double Uy, double Vx, double Vy, double Linha) eixoReserva = default;
            foreach (int ajuste in new[] { 0, 45, -45, 90, -90, 135, -135, 180 })
            {
                double rumo = rumoBase + ajuste * Math.PI / 180;
                ux = Math.Cos(rumo); uy = Math.Sin(rumo); vx = -uy * lado; vy = ux * lado;
                bracos = grupo.Select(p =>
                {
                    int dn = DnRamal(cargas[p], Diametro(p));
                    var b = new Braco { Peca = p, Dn = dn, Pontos = InicioDoBraco(p, dn, Math.Atan2(uy + vy, ux + vx)) };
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
            if (bracos.Any(b => !(b.Peca.DirecaoSaida?.Z < -0.999999) && Sobra(b) > 1e-6 && Sobra(b) < 3 * b.Dn))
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
                if (b.Peca.DirecaoSaida?.Z < -0.999999 && sobra > 1e-6 &&
                    Comprimento(ramal[0],ramal[1]) + sobra + ateTomada * Math.Sqrt(1 + declive*declive / 10000) <=
                    DistanciaVentilada[Array.IndexOf(Diametros,b.Dn)])
                {
                    var a = ramal[1];
                    ramal[1] = new Ponto(a.X, a.Y, a.Z - sobra);
                }
                var tomada = Avancar(b.InicioDiagonal, dx, dy, ateTomada, declive);
                double distanciaVent = 0;
                for (int j = 1; j < ramal.Count; j++) distanciaVent += Comprimento(ramal[j - 1], ramal[j]);
                distanciaVent += Comprimento(b.InicioDiagonal, tomada);
                if (distanciaVent > DistanciaVentilada[Array.IndexOf(Diametros, b.Dn)])
                    throw new ArgumentException($"Peça {b.Peca.Id}: a tomada excede a distância de ventilação da tabela 1.");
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
                if (uhc > (comBacia ? 60 : 36))
                    throw new ArgumentException($"Peça {b.Peca.Id}: ramal de ventilação fora da faixa da tabela 8.");
                int dnVent = comBacia ? (uhc <= 17 ? 50 : 75) : (uhc <= 12 ? 40 : uhc <= 18 ? 50 : 75);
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

        private static void Ventilar(Ponto tomada, double ux, double uy, int dn, double uhc, int? id,
            List<TrechoSanitario> trechos)
        {
            var cotovelo = Avancar(tomada, ux, uy, 250, -100);
            var espera = new Ponto(cotovelo.X, cotovelo.Y, cotovelo.Z + 400);
            trechos.Add(new TrechoSanitario(tomada, cotovelo, dn, uhc, TipoTrechoSanitario.Ventilacao, id));
            trechos.Add(new TrechoSanitario(cotovelo, espera, dn, uhc, TipoTrechoSanitario.Ventilacao, id));
        }

        private static double Comprimento(Ponto a, Ponto b)
        {
            double horizontal = RotaRamal.Horizontal(a, b), dz = b.Z - a.Z;
            return Math.Sqrt(horizontal * horizontal + dz * dz);
        }
    }
}
