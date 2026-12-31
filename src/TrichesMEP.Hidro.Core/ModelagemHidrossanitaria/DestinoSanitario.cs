using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;
using CustoDeRede = System.ValueTuple<int,int,double,int,double>;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    using ChaveDeChegada = (bool Compacto, Ponto Inicio, Ponto Fim, double Dn, double Uhc, Ponto? Tronco,
        double Reserva, double ReservaFinal, bool Contornar, bool Diagonal);
    using ResultadoDeChegada = (List<TrechoSanitario> Caminho, bool TentarVertical, string Geometria, double Deficit);

    /// <summary>Boca livre do modelo. Centro em mm, normal externa voltada ao ramal proposto.</summary>
    public sealed class DestinoSanitario
    {
        public DestinoSanitario(int elementoId, int conectorId, TipoTrechoSanitario rede, Ponto pontoMm,
            Ponto direcaoExterna, double dnMm)
        {
            ElementoId = elementoId; ConectorId = conectorId; Rede = rede;
            PontoMm = pontoMm; DirecaoExterna = direcaoExterna; DnMm = dnMm;
        }
        public int ElementoId { get; }
        public int ConectorId { get; }
        public TipoTrechoSanitario Rede { get; }
        public Ponto PontoMm { get; }
        public Ponto DirecaoExterna { get; }
        public double DnMm { get; }
        /// <summary>Distância em planta do encontro dos eixos à face da curva de 45° medida no tipo de tubo.</summary>
        public double? RecuoCurva45Mm { get; set; }
        public PerfilJuncaoLateral PerfilLateral { get; set; }
        /// <summary>A boca é a ponta livre de um tubo do modelo, e a normal dela dá a declividade desse tubo.</summary>
        public bool BocaDeTubo { get; set; }

        internal DestinoSanitario MaisBaixo(double mm) => new DestinoSanitario(ElementoId, ConectorId, Rede,
            new Ponto(PontoMm.X, PontoMm.Y, PontoMm.Z - mm), DirecaoExterna, DnMm)
            { RecuoCurva45Mm = RecuoCurva45Mm, PerfilLateral = PerfilLateral, BocaDeTubo = BocaDeTubo };

        // A chegada encaixa numa boca plana ou em contraqueda dentro da folga da luva: a rede nova sai certa, e o tubo do modelo não. É também
        // o que resta quando só a ponta dele é baixada. Não recusa, só avisa. Uma boca vertical dá queda infinita e não avisa.
        internal string AvisoDeDeclividade
        {
            get
            {
                const double ruidoPercentual = .05;
                double minimo = DeclividadeRamal.MinimoUsual(DnMm);
                double queda = DeclividadeRamal.QuedaPercentual(-DirecaoExterna.Z, Horizontal(default, DirecaoExterna));
                if (!BocaDeTubo || queda >= minimo - ruidoPercentual) return null;
                string situacao = queda < -ruidoPercentual ? $"em contraqueda de {TextoTracadoRamal.Numero(-queda)}%, e o mínimo usual é {minimo}%"
                    : $"a {TextoTracadoRamal.Numero(Math.Max(0, queda))}%, abaixo do mínimo usual de {minimo}%";
                return $"Destino {ElementoId}: o tubo DN {DnMm:0} está {situacao}. Confira a declividade dele antes de ligar.";
            }
        }

        internal static IReadOnlyList<DestinoSanitario> Validar(IReadOnlyList<DestinoSanitario> destinos,
            IEnumerable<TipoTrechoSanitario> redes)
        {
            if (destinos == null || destinos.Count == 0) return Array.Empty<DestinoSanitario>();
            foreach (var d in destinos)
            {
                if (d == null || d.ElementoId <= 0 || d.ConectorId < 0 || !Medida.Finito(d.PontoMm) ||
                    !Medida.Positivo(d.DnMm) || (d.RecuoCurva45Mm.HasValue && !Medida.Positivo(d.RecuoCurva45Mm.Value)) || !Medida.Finito(d.DirecaoExterna) ||
                    Math.Abs(Medida.Comprimento(default, d.DirecaoExterna) - 1) > 0.001)
                    throw new ArgumentException("O destino exige ID, conector livre, coordenadas, eixo unitário e diâmetro válidos.");
                if (!redes.Contains(d.Rede)) throw new ArgumentException($"Destino {d.ElementoId}: a seleção não possui ramal de {d.Rede}.");
            }
            if (destinos.GroupBy(d => d.Rede).Any(g => g.Count() > 1) ||
                destinos.GroupBy(d => (d.ElementoId,d.ConectorId)).Any(g => g.Count() > 1))
                throw new ArgumentException("Selecione uma única boca de destino distinta para cada rede.");
            return Array.AsReadOnly(destinos.OrderBy(d => d.Rede).ToArray());
        }
    }

    public static partial class PlanejadorSanitario
    {
        private static List<TrechoSanitario> CombinarRedesComDestino(
            IEnumerable<IGrouping<TipoTrechoSanitario,PecaSanitaria>> grupos,PecaSanitaria[] saidas,
            Dictionary<PecaSanitaria,double> cargas,List<TrechoSanitario> entradas,
            IReadOnlyList<DestinoSanitario> alvos,int lado,Ponto? rumo=null)
        {
            var bancos=new List<List<List<TrechoSanitario>>>();
            var custos=new Dictionary<List<TrechoSanitario>,CustoDeRede>();
            foreach(var grupo in grupos.OrderBy(g=>g.Key))
            {
                var pecas=grupo.ToArray();
                var banco=new List<List<TrechoSanitario>>();
                var destino=alvos.Where(d=>d.Rede==grupo.Key).ToArray();
                var fixas=entradas.Where(t=>t.Tipo==grupo.Key).ToList();
                bool orientar=rumo.HasValue && destino.Length==0;
                var recusas=new RecusasDeChegada();
                string motivo=null, recusaDaTomada=null;
                // A/B fixa o lado da primeira rede. Cada rede vizinha é livre para chegar ao
                // seu próprio receptor por outro lado e por outro eixo.
                foreach(int l in bancos.Count==0 ? new[]{lado} : new[]{1,-1})
                {
                    // Uma pia ou máquina isolada pode chegar diretamente ao seu receptor,
                    // com a tomada de ventilação no próprio braço antes do primeiro desvio.
                    if(grupo.Key!=TipoTrechoSanitario.Esgoto && pecas.Length==1 && destino.Length==1 &&
                        pecas[0].DirecaoSaida is Ponto eixoSaida && Math.Abs(eixoSaida.Z)<0.05 && cargas[pecas[0]]<=MaximoUhcSemBacia)
                    {
                        var p=pecas[0];
                        int dn=DnRamal(cargas[p],Diametro(p));
                        double h=Math.Sqrt(eixoSaida.X*eixoSaida.X+eixoSaida.Y*eixoSaida.Y);
                        double ux=eixoSaida.X/h,uy=eixoSaida.Y/h;
                        double queda=Math.Max(DeclividadeRamal.MinimoUsual(dn),-100*eixoSaida.Z/h);
                        var tomada=Avancar(p.SaidaMm,ux,uy,3*dn,queda);
                        var direta=new List<TrechoSanitario>{new TrechoSanitario(p.SaidaMm,tomada,dn,cargas[p],grupo.Key,p.Id),
                            new TrechoSanitario(tomada,Avancar(tomada,ux,uy,600,queda),dn,cargas[p],grupo.Key,null)};
                        Ventilar(tomada,-l*uy,l*ux,DnVentilacao(cargas[p], comBacia: false),cargas[p],p.Id,direta);
                        Registrar(direta);
                    }
                    if (orientar)
                        foreach (var direta in SaidasOrientadas(pecas, cargas, fixas, grupo.Key, l,
                            rumo.Value, SaidaDireta, recusa => motivo = recusa))
                            Registrar(direta);
                    foreach (var (eixo, compacto, giro) in VariantesDaBateria(EixosDaBateria(pecas)))
                    {
                        var ramal=new List<TrechoSanitario>(fixas);
                        try { TracarGrupo(pecas,cargas,l,giro,grupo.Key,ramal,compacto,eixo,emPlanta:orientar); }
                        catch(ArgumentException e) { motivo=e.Message; continue; }
                        Registrar(ramal);
                    }
                    if(grupo.Key==TipoTrechoSanitario.Esgoto)
                        foreach(var compacta in RotasDaCaixa(pecas,cargas,l,destino.FirstOrDefault()))
                        {
                            var ramal=new List<TrechoSanitario>(fixas);
                            ramal.AddRange(compacta);
                            Registrar(ramal);
                        }
                }
                if(orientar && banco.All(r=>custos[r].Item1>0))
                    foreach (var candidata in SaidasOrientadas(pecas, cargas, fixas, grupo.Key, lado, rumo.Value, SaidasProlongadas))
                        Registrar(candidata);
                if(banco.Count==0)
                    throw new ArgumentException(ComRecusaDaTomada(recusas.Motivo ?? $"Rede {grupo.Key}: {motivo ?? "as tubulações interferem entre si."}",recusaDaTomada));
                bancos.Add(banco.OrderBy(r=>custos[r]).ToList());

                void Registrar(List<TrechoSanitario> ramal)
                {
                    var foraDaNorma=ConferirTomadas(ramal, saidas);
                    if(foraDaNorma!=null) { motivo=recusaDaTomada=foraDaNorma; return; }
                    if(orientar && !TentarOrientarSaida(ramal,grupo.Key,rumo.Value)) return;
                    if(destino.Length>0 ? !LigarDestino(ramal,destino[0],recusas) : InterferenciaSanitaria.TemChoque(ramal)) return;
                    if(!banco.Any(outra=>outra.Count==ramal.Count && outra.Zip(ramal,(a,b)=>
                        a.Tipo==b.Tipo && a.PecaId==b.PecaId && a.InicioMm.Equals(b.InicioMm) && a.FimMm.Equals(b.FimMm) &&
                        a.DnMm==b.DnMm).All(igual=>igual)))
                    {
                        banco.Add(ramal);
                        custos[ramal]=CustoParaEscolha(ramal,saidas,rumo.HasValue,orientar ? alvos : null);
                    }
                }
            }
            var combinacao=new List<TrechoSanitario>();
            List<TrechoSanitario> melhor=null;
            CustoDeRede menorCusto=default;
            var minimoRestante=new CustoDeRede[bancos.Count+1];
            for(int i=bancos.Count-1;i>=0;i--)
                minimoRestante[i]=Somar(custos[bancos[i][0]],minimoRestante[i+1]);
            Combinar(0,default);
            if(melhor==null) throw new ArgumentException("Cada rede alcança o seu destino separadamente. As combinações avaliadas interferem entre si.");
            return melhor;

            CustoDeRede Somar(CustoDeRede a,CustoDeRede b) =>
                (a.Item1+b.Item1,a.Item2+b.Item2,a.Item3+b.Item3,a.Item4+b.Item4,a.Item5+b.Item5);
            void Combinar(int i,CustoDeRede custo)
            {
                if(i==bancos.Count)
                {
                    if(melhor==null || custo.CompareTo(menorCusto)<0) { melhor=combinacao.ToList(); menorCusto=custo; }
                    return;
                }
                foreach(var ramal in bancos[i])
                {
                    var proximo=Somar(custo,custos[ramal]);
                    if(melhor!=null && Somar(proximo,minimoRestante[i+1]).CompareTo(menorCusto)>=0) break;
                    int inicio=combinacao.Count;
                    combinacao.AddRange(ramal);
                    if(inicio==0 || !InterferenciaSanitaria.TemChoque(combinacao,inicio)) Combinar(i+1,proximo);
                    combinacao.RemoveRange(inicio,ramal.Count);
                }
            }
        }

        // Uma memória por destino e por estudo, compartilhada entre lados e posições do tê.
        internal sealed class MemoriaDeChegadas
        {
            internal readonly Dictionary<ChaveDeChegada, ResultadoDeChegada> Padrao = new();
            internal readonly Dictionary<ChaveDeChegada, ResultadoDeChegada> Compacta = new();
        }

        private sealed class RecusasDeChegada
        {
            public bool PermitirBocaCurta { get; }
            private double _menorDeficit = double.PositiveInfinity, _ultimoDeficit = double.PositiveInfinity;
            public double MenorDeficit => _menorDeficit;
            private string _geometria, _altura, _ultimaGeometria;
            public string Motivo => _altura ?? _geometria;
            private readonly Dictionary<ChaveDeChegada, ResultadoDeChegada> _chegadas;

            public RecusasDeChegada(MemoriaDeChegadas memoria = null, bool permitirBocaCurta = false)
            {
                PermitirBocaCurta = permitirBocaCurta;
                _chegadas = memoria == null ? new() : permitirBocaCurta ? memoria.Compacta : memoria.Padrao;
            }

            public void Geometria(DestinoSanitario d, string motivo)
            {
                _ultimaGeometria = motivo;
                _geometria = $"Destino {d.ElementoId}, boca {d.ConectorId} ({d.Rede}): {motivo}";
            }

            public List<TrechoSanitario> Chegada(TrechoSanitario trecho,Ponto? tronco,DestinoSanitario d,bool diagonal,
                bool contornar,bool compacto,double reserva,double reservaFinal,out bool tentarVertical)
            {
                var chave = (compacto, trecho.InicioMm, trecho.FimMm, trecho.DnMm, trecho.Uhc, tronco,
                    reserva, reservaFinal, contornar, diagonal);
                if (!_chegadas.TryGetValue(chave, out var guardada))
                {
                    _ultimaGeometria = null;
                    _ultimoDeficit = double.PositiveInfinity;
                    var caminho = ChegadaAoConector(trecho, tronco, d, this, diagonal, contornar, out tentarVertical, compacto, reserva, reservaFinal);
                    _chegadas.Add(chave, (caminho, tentarVertical, _ultimaGeometria, _ultimoDeficit));
                    return caminho;
                }
                if (guardada.Geometria != null) Geometria(d, guardada.Geometria);
                if (!double.IsInfinity(guardada.Deficit)) Altura(d, guardada.Deficit);
                tentarVertical=guardada.TentarVertical;
                return guardada.Caminho;
            }

            internal bool ChegadaJaRecusada(TrechoSanitario trecho, Ponto? tronco, double reserva, bool compacto = true, double reservaFinal = 0) =>
                _chegadas.TryGetValue((compacto, trecho.InicioMm, trecho.FimMm, trecho.DnMm, trecho.Uhc, tronco, reserva, reservaFinal, false, true), out var direta) &&
                direta.Caminho == null && !direta.TentarVertical &&
                _chegadas.TryGetValue((compacto, trecho.InicioMm, trecho.FimMm, trecho.DnMm, trecho.Uhc, tronco, reserva, reservaFinal, true, true), out var contorno) &&
                contorno.Caminho == null && !contorno.TentarVertical &&
                // Se outro lado mediu a recusa, recupere o diagnóstico só depois de conferir o montante.
                (compacto || _menorDeficit <= Math.Min(direta.Deficit, contorno.Deficit) &&
                    _ultimaGeometria == (contorno.Geometria ?? direta.Geometria));

            public void Altura(DestinoSanitario d, double mm)
            {
                if (mm < _ultimoDeficit) _ultimoDeficit = mm;
                if (mm >= _menorDeficit) return;
                _menorDeficit = mm;
                string cm = (Math.Ceiling(mm) / 10).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR"));
                _altura = $"Destino {d.ElementoId}, boca {d.ConectorId} ({d.Rede}): faltam {cm} cm de queda neste traçado.";
            }
        }

        // Uma diagonal entre dois trechos retos pode mudar de estação mantendo as mesmas
        // curvas e bocas. Ofereça essa alternativa quando poupar curvas e comprimento
        // em relação à segunda implantação, preservando também a implantação anterior.
        private static void TestarAproximacaoMaisLonga(List<AlternativaSanitaria> alternativas, PecaSanitaria[] pecas,
            DestinoSanitario d, List<string> pendencias)
        {
            if (Math.Abs(d.DirecaoExterna.Z) > 0.1 || alternativas.Any(a => a.DeficitBolsasMm > 0 || a.ReducaoNaJuncao)) return;
            var avaliadas = alternativas.Select(a => new { Rede = a, Custo = CustoParaEscolha(a.Trechos, pecas, true) })
                .OrderBy(a => a.Custo).ToArray();
            if (avaliadas[0].Custo.Primeiro >= avaliadas[1].Custo.Primeiro) return;
            var rede = avaliadas[0].Rede.Trechos;
            var final = rede.Last(t => t.Tipo == d.Rede);
            var coletor = rede.Where(t => t.Tipo == d.Rede && !t.PecaId.HasValue && t.Uhc == final.Uhc).ToArray();
            if (coletor.Length != 3 || coletor.Any(t => t.DnMm != final.DnMm) ||
                !coletor[0].FimMm.Equals(coletor[1].InicioMm) || !coletor[1].FimMm.Equals(final.InicioMm)) return;
            var nova = rede.Except(coletor).ToList();
            nova.Add(coletor[0]);
            double retaFinal = Medida.Horizontal(final.InicioMm, final.FimMm);
            double reservaFinal = retaFinal + Math.Max(6 * final.DnMm, Medida.Horizontal(pecas[0].SaidaMm, pecas[1].SaidaMm));
            if (!LigarDestino(nova, d, new RecusasDeChegada(), reservaFinal: reservaFinal)) return;
            var custo = CustoParaEscolha(nova, pecas, true);
            if (custo.Primeiro != avaliadas[0].Custo.Primeiro || custo.Segundo > avaliadas[1].Custo.Segundo) return;
            var mesmaJuncao = avaliadas[0].Rede;
            alternativas[alternativas.IndexOf(mesmaJuncao)] = new AlternativaSanitaria("Mesmo ramal, aproximação curta na espera",
                rede.ToList(), pendencias) { DestinosAtendidos = mesmaJuncao.DestinosAtendidos };
            alternativas.Add(new AlternativaSanitaria("Mesmo ramal, aproximação longa na espera", nova, pendencias)
                { DestinosAtendidos = mesmaJuncao.DestinosAtendidos });
        }

        private static int UltimoColetorDaRede(List<TrechoSanitario> trechos, TipoTrechoSanitario rede)
        {
            for (int i = trechos.Count - 1; i >= 0; i--)
                if (trechos[i].Tipo == rede && !trechos[i].PecaId.HasValue) return i;
            return -1;
        }

        // O tronco passante é o trecho mais alinhado com a saída. Um ramo de 45° não é tronco.
        private static Ponto? TroncoPassanteNaSaida(List<TrechoSanitario> trechos, TrechoSanitario terminal)
        {
            var saida = Diferenca(terminal.FimMm, terminal.InicioMm);
            double limite = Math.Cos(Math.PI / 18);
            Ponto? tronco = null;
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo != terminal.Tipo || Medida.Comprimento(t.FimMm, terminal.InicioMm) > Medida.Epsilon) continue;
                var eixo = Diferenca(t.FimMm, t.InicioMm);
                double cos = Cosseno(eixo, saida);
                if (cos >= limite && (tronco == null || cos > limite))
                {
                    tronco = eixo;
                    limite = cos;
                }
            }
            return tronco;
        }

        private static bool LigarDestino(List<TrechoSanitario> trechos, DestinoSanitario d,
            RecusasDeChegada recusas,bool compacto=false,double reservaInicial=0,double reservaFinal=0, bool montanteSemChoque=false)
        {
            // O trecho final livre parte da última junção ou da última tomada do circuito.
            int i = UltimoColetorDaRede(trechos, d.Rede);
            if (i < 0) { recusas.Geometria(d,"falta uma saída de coletor para esta rede."); return false; }
            var terminal = trechos[i];
            if (terminal.DnMm - d.DnMm > TracadoRamal.ToleranciaDeDnMm)
            {
                recusas.Geometria(d,$"o coletor DN {terminal.DnMm:0} não pode descarregar em DN {d.DnMm:0}.");
                return false;
            }
            var tronco = TroncoPassanteNaSaida(trechos, terminal);
            trechos.RemoveAt(i);
            if (recusas.ChegadaJaRecusada(terminal, tronco, compacto ? reservaInicial : 0, compacto, reservaFinal)) return false;
            if (!montanteSemChoque && InterferenciaSanitaria.TemChoque(trechos)) return false;
            for (int tentativa = 0; tentativa < 2; tentativa++)
            {
                bool contornar = tentativa == 1;
                if (Encaixa(Chegada(true, contornar, out bool tentarVertical))) return true;
                if (tentarVertical && Encaixa(Chegada(false,contornar,out _))) return true;
            }
            return false;
            List<TrechoSanitario> Chegada(bool diagonal,bool contornar,out bool tentarVertical) =>
                recusas.Chegada(terminal,tronco,d,diagonal,contornar,compacto,compacto ? reservaInicial : 0,reservaFinal,out tentarVertical);

            bool Encaixa(List<TrechoSanitario> novos)
            {
                if (novos==null) return false;
                int inicio=trechos.Count;
                trechos.AddRange(novos);
                if (!InterferenciaSanitaria.TemChoque(trechos,inicio)) return true;
                recusas.Geometria(d,"o traçado de chegada interfere em outra tubulação proposta.");
                trechos.RemoveRange(inicio,novos.Count);
                return false;
            }
        }

        private static double Cosseno(Ponto a, Ponto b) =>
            ProdutoEscalar(a,b)/Math.Sqrt(ProdutoEscalar(a,a)*ProdutoEscalar(b,b));

        // Comprimento em planta e queda que os trechos dividem até a boca. O joelho encostado na boca não tem tubo que acomode a diferença
        // de inclinação: o vértice fica no eixo do receptor, e só o que vem antes divide a queda.
        // shortcut: a boca mais plana que a declividade mínima segue com a queda uniforme; rever quando o Revit medir esse encaixe.
        private static (double Comprimento,double Queda) AntesDaBoca(List<Ponto> planta,DestinoSanitario d,int dn,
            double minimo,double queda)
        {
            var n=d.DirecaoExterna;
            double comprimento=Enumerable.Range(1,planta.Count-1).Sum(i=>Medida.Horizontal(planta[i-1],planta[i]));
            double ultimo=Medida.Horizontal(planta[planta.Count-2],planta[planta.Count-1]);
            double daBoca=n.Z/Math.Sqrt(n.X*n.X+n.Y*n.Y);
            bool joelhoNaBoca=planta.Count>2 && d.RecuoCurva45Mm.HasValue && Math.Abs(ultimo-d.RecuoCurva45Mm.Value)<=ToleranciaDoJoelhoNaBocaMm &&
                daBoca>=minimo-1e-6 && n.Z<=0.1 && Math.Abs(d.DnMm-dn)<=TracadoRamal.ToleranciaDeDnMm;
            return joelhoNaBoca ? (comprimento-ultimo,queda-ultimo*daBoca) : (comprimento,queda);
        }

        private static List<TrechoSanitario> ChegadaAoConector(TrechoSanitario terminal, Ponto? tronco, DestinoSanitario d,
            RecusasDeChegada recusas, bool preferirDiagonal,bool contornar, out bool tentarVertical,bool compacto,double reservaInicial,double reservaFinal=0)
        {
            tentarVertical=false;
            var a = terminal.InicioMm;
            int dn = (int)Math.Round(terminal.DnMm);
            var n = d.DirecaoExterna;
            bool vertical = n.Z >= TracadoRamal.CossenoDeAlinhamento;
            bool diagonal = Math.Abs(n.Z - Math.Sqrt(0.5)) < 0.015;
            if (!vertical && !diagonal && (n.Z < -0.025 || n.Z > 0.1))
            { recusas.Geometria(d,"a orientação da boca não admite chegada por gravidade com as conexões previstas."); return null; }
            bool transicao = d.DnMm - dn > TracadoRamal.ToleranciaDeDnMm;
            double reserva = diagonal ? (transicao ? 4.5 : 3)*d.DnMm : 0;
            var b = new Ponto(d.PontoMm.X+reserva*n.X, d.PontoMm.Y+reserva*n.Y, d.PontoMm.Z+reserva*n.Z);
            double horizontal = Medida.Horizontal(a, terminal.FimMm);
            var u = new Ponto((terminal.FimMm.X-a.X)/horizontal, (terminal.FimMm.Y-a.Y)/horizontal,0);
            double minimo = DeclividadeRamal.MinimoUsual(dn)/100;
            double distancia = Medida.Horizontal(a,b);
            // Um cotovelo só ocupa comprimento quando há mudança de direção. A junção e o conector
            // podem estar no mesmo alinhamento, com uma pequena luva de tubo entre suas bolsas.
            bool reto = distancia > Medida.Epsilon && (b.X-a.X)*u.X+(b.Y-a.Y)*u.Y > 0 &&
                Math.Abs((b.X-a.X)*u.Y-(b.Y-a.Y)*u.X) < 0.01 &&
                (vertical || -(n.X*u.X+n.Y*u.Y)/Math.Sqrt(n.X*n.X+n.Y*n.Y) > Math.Cos(Math.PI/720));
            var planta = reto ? new List<Ponto>{a,b} :
                LigacaoCaixaSanitaria.CaminhoDe45(a,b,u,vertical ? (Ponto?)null : n,dn,resguardarFace:!contornar,compacto:compacto,minimoInicial:reservaInicial,minimoFinal:reservaFinal);
            if(recusas.PermitirBocaCurta && !vertical && !diagonal && !reto)
            {
                // Um único joelho pode encostar no tubo receptor. O comprimento cortado
                // que sobra entre as bolsas é conferido com a família na montagem do Revit.
                double nh=Math.Sqrt(n.X*n.X+n.Y*n.Y), vx=-n.X/nh, vy=-n.Y/nh;
                double det=u.X*vy-u.Y*vx;
                if(Math.Abs(Math.Acos(Math.Max(-1,Math.Min(1,u.X*vx+u.Y*vy)))-Math.PI/4)<=Math.PI/360)
                {
                    double dx=b.X-a.X, dy=b.Y-a.Y;
                    double primeiro=(dx*vy-dy*vx)/det, ultimo=(u.X*dy-u.Y*dx)/det;
                    double minimoNaBoca=ReservaNaBocaMm(dn, d.RecuoCurva45Mm);
                    if(primeiro>=reservaInicial && ultimo>=minimoNaBoca-1e-6)
                        planta=new List<Ponto>{a,Avancar(a,u.X,u.Y,primeiro,0),b};
                }
            }
            if (planta == null)
            { recusas.Geometria(d,"sem espaço para aproximar os eixos das duas bocas com curvas de 45°."); return null; }
            var (comprimento,queda) = AntesDaBoca(planta,d,dn,minimo,a.Z-b.Z);
            double sobra = queda-comprimento*minimo;
            if (sobra < -1e-6) { recusas.Altura(d,-sobra); return null; }
            var pontos=new List<Ponto>{a};
            double declive = minimo;
            int trechoDiagonal = -1;
            double projecaoDiagonal = 0;
            if (vertical)
            {
                if (sobra < 2*d.DnMm) { recusas.Altura(d,2*d.DnMm-sobra); return null; }
            }
            else
            {
                double uniforme=queda/comprimento;
                double nominalFinal = diagonal ? minimo : n.Z/Math.Sqrt(n.X*n.X+n.Y*n.Y);
                // O passante da última junção fica em linha até a quebra que a luva monta, o limite da topologia, medida entre o
                // tronco que chega e a saída, com o desvio em planta. Sem tronco não há passante: a saída parte de um joelho, de
                // um ramo ou de uma peça, com o encaixe de 1,25° contra a declividade mínima.
                var chega = tronco ?? new Ponto(u.X,u.Y,-minimo);
                double cossenoMinimo = tronco.HasValue ? TracadoRamal.CossenoDeAlinhamento : Math.Cos(Math.PI/144);
                bool SaiDoNo(double i) => Cosseno(chega,new Ponto(u.X,u.Y,-i)) >= cossenoMinimo;
                // Na boca, a família liga direto com ajuste de declividade: aceita o ramal a 2% numa boca plana (1,15°).
                // A boca diagonal recebe a chegada num joelho de 45°, com o mesmo encaixe.
                // shortcut: a boca com caimento de tubo (desde o mínimo) fica no limite da luva, e um tubo mais plano ainda passa até 1,25°,
                // com o aviso de declividade. Separar por BocaDeTubo se a luva não montar num deles.
                double naBoca = !diagonal && nominalFinal >= DeclividadeRamal.MinimoUsual(d.DnMm)/100-1e-6 ?
                    TracadoRamal.LimiteDeAlinhamentoGraus*Math.PI/180 : Math.PI/144;
                // Pequenas diferenças se acomodam no encaixe. Saltos maiores exigem uma queda
                // vertical com dois joelhos e devem respeitar espaço e cotas reais do conector.
                if (SaiDoNo(uniforme) && Math.Abs(Math.Atan(uniforme)-Math.Atan(nominalFinal)) <= naBoca)
                { declive=uniforme; sobra=0; }
                else if (!SaiDoNo(minimo) || Math.Abs(Math.Atan(minimo)-Math.Atan(nominalFinal)) > naBoca)
                { recusas.Geometria(d,"a diferença de cota e a inclinação da boca não acomodam os encaixes."); return null; }
                if (sobra > 1e-6)
                {
                    // Uma mudança de nível de 45° precisa de duas curvas coplanares e de
                    // comprimento reto antes e depois delas. Conserva a direção na junção e no destino.
                    projecaoDiagonal=sobra/(1-minimo);
                    if (preferirDiagonal && projecaoDiagonal*Math.Sqrt(2) >= 1.5*dn)
                        trechoDiagonal=Enumerable.Range(1,planta.Count-1).FirstOrDefault(i =>
                            Medida.Horizontal(planta[i-1],planta[i]) >= 4*dn+projecaoDiagonal);
                    tentarVertical=trechoDiagonal>0 && sobra>=2*dn;
                    if (trechoDiagonal<=0)
                    {
                        if (sobra < 2*dn) { recusas.Geometria(d,"falta espaço para acomodar a diferença de cota com curvas."); return null; }
                        if (planta.Count==2)
                        {
                            if (comprimento < 4*dn) { recusas.Geometria(d,"falta comprimento para as curvas da queda vertical."); return null; }
                            planta.Insert(1,new Ponto((a.X+b.X)/2,(a.Y+b.Y)/2,0));
                        }
                    }
                }
            }
            double z=a.Z;
            for (int i=1; i<planta.Count; i++)
            {
                var anterior=planta[i-1];
                double extensao=Medida.Horizontal(anterior,planta[i]);
                var p=planta[i];
                if (i==trechoDiagonal)
                {
                    double ux=(p.X-anterior.X)/extensao, uy=(p.Y-anterior.Y)/extensao;
                    double retoInicial=(extensao-projecaoDiagonal)/2;
                    var alto=Avancar(new Ponto(anterior.X,anterior.Y,z),ux,uy,retoInicial,100*declive);
                    pontos.Add(alto);
                    pontos.Add(Avancar(alto,ux,uy,projecaoDiagonal,100));
                    z-=sobra;
                }
                z-=extensao*declive;
                pontos.Add(new Ponto(p.X,p.Y,z));
                if (sobra>1e-6 && trechoDiagonal<=0 && i==(vertical ? planta.Count-1 : 1))
                { z-=sobra; pontos.Add(new Ponto(p.X,p.Y,z)); }
            }
            pontos[pontos.Count-1] = b;
            if (diagonal) pontos.Add(d.PontoMm);
            if (transicao)
            {
                var fim=pontos.Last(); var inicio=pontos[pontos.Count-2];
                if (Medida.Comprimento(inicio,fim) < 4*d.DnMm)
                { recusas.Geometria(d,"falta trecho reto para a transição de diâmetro antes da boca."); return null; }
                pontos.Insert(pontos.Count-1,new Ponto((fim.X+inicio.X)/2,(fim.Y+inicio.Y)/2,(fim.Z+inicio.Z)/2));
            }
            var trechos=new List<TrechoSanitario>();
            for (int i=1;i<pontos.Count;i++)
                trechos.Add(new TrechoSanitario(pontos[i-1],pontos[i],transicao && i==pontos.Count-1 ? d.DnMm : dn,
                    terminal.Uhc,terminal.Tipo,null));
            if (contornar && !vertical)
            {
                // A montante pode contornar a ponta do tubo. Reserve o corpo no sentido
                // oposto à normal da boca, em vez de impedir toda a metade posterior da planta.
                double alcance=pontos.Max(p=>Medida.Comprimento(p,d.PontoMm))+d.DnMm;
                var interno=new Ponto(d.PontoMm.X-alcance*n.X,d.PontoMm.Y-alcance*n.Y,d.PontoMm.Z-alcance*n.Z);
                var receptor=new TrechoSanitario(d.PontoMm,interno,d.DnMm,0,d.Rede,null);
                foreach(var trecho in trechos.Take(trechos.Count-1))
                    if(InterferenciaSanitaria.TemChoque(new[]{trecho,receptor}))
                    { recusas.Geometria(d,"o trajeto de aproximação atravessa o prolongamento do receptor."); return null; }
            }
            return trechos;
        }
    }
}
