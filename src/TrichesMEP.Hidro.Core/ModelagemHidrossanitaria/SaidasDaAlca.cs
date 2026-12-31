using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class SaidasDaAlca
    {
        private sealed class Tomada
        {
            internal Ponto Eixo;
            internal List<TrechoSanitario> Alca;
            internal List<TrechoSanitario> Ligacao;
            internal SaidaDeVentilacao Original;
        }

        internal static IReadOnlyList<AlternativaSanitaria> Variar(AlternativaSanitaria baseLocal,
            AlternativaSanitaria encaminhada, IReadOnlyList<ColunaVentilacao> colunas, IReadOnlyDictionary<TrechoSanitario,int> receptores)
        {
            var topologia = TopologiaConexoesSanitarias.Analisar(baseLocal.Trechos);
            var esperas = baseLocal.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            var prolongamentos = encaminhada.Trechos.Skip(baseLocal.Trechos.Count).ToArray();
            var volumes = Volumes(colunas);
            // O roteador só ensaia a ligação nova. A alça que passa dentro de uma coluna, receptora ou não, sai com o aviso.
            var avisos = AvisosDeAlcaNaColuna(esperas, volumes);
            var original = encaminhada.ComTrechos(encaminhada.Nome, encaminhada.Trechos.ToList(), encaminhada.Pendencias.Concat(avisos).ToList());
            var tomadas = new List<Tomada>();
            foreach (var no in topologia.Nos.Where(n => n.Ventilacao))
            {
                var eixo = no.Portas[1].Direcao;
                // Numa descida a 45° ou mais, uma junção orientada para cima pode ter outra geometria.
                if (Math.Abs(eixo.Z) >= 1 / Math.Sqrt(2)-1e-8) continue;
                var primeiro = baseLocal.Trechos[topologia.Segmentos[no.Portas[2].IndiceSegmento].IndiceOrigem];
                var alca = Seguir(primeiro.InicioMm, primeiro.PecaId, esperas);
                if (alca.Count == 0 || alca.Count > 2 || alca.Any(t => t.FimMm.Z <= t.InicioMm.Z)) continue;
                bool vertical = Medida.Horizontal(primeiro.InicioMm, primeiro.FimMm) < Medida.Epsilon;
                if (alca.Count == 1 ? !vertical : vertical ||
                    Medida.Horizontal(alca[1].InicioMm, alca[1].FimMm) >= Medida.Epsilon) continue;
                var ligacao = Seguir(alca.Last().FimMm, primeiro.PecaId, prolongamentos);
                // Uma boca explícita na própria espera já tem posição e direção prescritas pelo modelo.
                if (baseLocal.DestinosAtendidos.Any(d => d.Rede == TipoTrechoSanitario.Ventilacao &&
                    d.PontoMm.Equals(alca.Last().FimMm))) continue;
                tomadas.Add(new Tomada { Eixo=eixo, Alca=alca, Ligacao=ligacao,
                    Original=vertical ? SaidaDeVentilacao.PeloTopo : SaidaDeVentilacao.TeInclinadoComJoelho45 });
            }
            if (tomadas.Count == 0) return new[] { original };

            // A alça que nenhuma saída refaz continua na mesma posição em todas as opções, com o aviso dela.
            var avisosDasMantidas = AvisosDeAlcaNaColuna(esperas.Except(tomadas.SelectMany(t => t.Alca)), volumes);
            // Cota de chegada de cada espera ligada pelo roteador, que confere margem e espaçamento por coluna (coluna.Id).
            var chegadas = receptores.ToDictionary(r => r.Key, r => Seguir(r.Key.FimMm,r.Key.PecaId,prolongamentos).LastOrDefault()?.FimMm.Z);
            var resultados = new List<AlternativaSanitaria>();
            bool substitui = false;
            var formas = new[] { SaidaDeVentilacao.PeloTopo, SaidaDeVentilacao.TeInclinadoComJoelho45 };
            foreach (var forma in formas)
            {
                // Preferir o lado já selecionado pelo traçado. Se ele estiver ocupado, tentar o oposto uma vez.
                var lados = forma==SaidaDeVentilacao.PeloTopo ? new[] {1} : new[] {1,-1};
                foreach (int lado in lados)
                {
                    var rede = Propor(forma,lado);
                    if (rede == null) continue;
                    resultados.Add(rede);
                    // Só a variante da mesma forma e do mesmo lado toma o lugar do traçado original.
                    substitui |= forma == tomadas[0].Original && lado == 1;
                    break;
                }
            }
            // Preservar os arranjos mistos do executivo e o traçado que já tinha uma passagem viável. Aquele em que uma alça
            // refeita pelas saídas passa dentro de uma coluna só fica quando nenhuma variante passou.
            bool mista = tomadas.Any(t => t.Original != tomadas[0].Original);
            bool refeitaNaColuna = AvisosDeAlcaNaColuna(tomadas.SelectMany(t => t.Alca), volumes).Length > 0;
            if (resultados.Count == 0 || !refeitaNaColuna && (!substitui || mista)) resultados.Add(original);
            return resultados;

            AlternativaSanitaria Propor(SaidaDeVentilacao forma,int lado)
            {
                var trocas = new Dictionary<TrechoSanitario,List<TrechoSanitario>>();
                var retirar = new HashSet<TrechoSanitario>();
                var cotasDeChegada = new Dictionary<TrechoSanitario,double?>(chegadas);
                foreach (var tomada in tomadas)
                {
                    int? alvo = receptores.TryGetValue(tomada.Alca.Last(),out var id) ? id : (int?)null;
                    var nova = Tracar(tomada, forma,lado,volumes.FirstOrDefault(c => c.PecaId==alvo));
                    if (nova == null) return null;
                    if (volumes.Any(coluna => coluna.PecaId!=alvo && nova.Any(t =>
                        InterferenciaSanitaria.TemChoque(new[] { coluna,t },1)))) return null;
                    if (tomada.Ligacao.Count > 0) cotasDeChegada[tomada.Alca.Last()] = nova.Last().FimMm.Z;
                    trocas.Add(tomada.Alca[0], nova);
                    retirar.UnionWith(tomada.Alca);
                    retirar.UnionWith(tomada.Ligacao);
                }
                var trechos = new List<TrechoSanitario>();
                foreach (var t in encaminhada.Trechos)
                {
                    if (trocas.TryGetValue(t,out var novos)) trechos.AddRange(novos);
                    else if (!retirar.Contains(t)) trechos.Add(t);
                }
                if (InterferenciaSanitaria.TemChoque(trechos)) return null;
                // Uma chegada que subiu passa de novo pelas regras do roteador, só entre as chegadas da sua coluna: um tubo no
                // mesmo prumo, ou qualquer trecho que termine no eixo, não conta. Nenhuma desce, por isso basta a margem do topo.
                foreach (var coluna in volumes)
                {
                    var cotas = cotasDeChegada.Where(c => c.Value.HasValue && receptores[c.Key]==coluna.PecaId)
                        .Select(c => c.Value.Value).OrderBy(c => c).ToArray();
                    if (cotas.Length > 0 && cotas[cotas.Length-1] >
                        coluna.FimMm.Z-EncaminhamentoVentilacao.MargemNasPontas(coluna.DnMm)+Medida.Epsilon) return null;
                    for (int i = 1; i < cotas.Length; i++)
                        if (cotas[i]-cotas[i-1] < EncaminhamentoVentilacao.EspacamentoEntreChegadas(coluna.DnMm)-Medida.Epsilon) return null;
                }
                var nome = forma == SaidaDeVentilacao.PeloTopo ? "Alça pelo topo" : "Alça com tê inclinado + joelho de 45°";
                var variante = encaminhada.ComTrechos(encaminhada.Nome + " · " + nome, trechos,
                    encaminhada.Pendencias.Concat(avisosDasMantidas).ToList());
                variante.DeficitBolsasMm = baseLocal.DeficitBolsasMm;
                variante.ReducaoNaJuncao = baseLocal.ReducaoNaJuncao;
                return variante;
            }
        }

        private static TrechoSanitario[] Volumes(IEnumerable<ColunaVentilacao> colunas) =>
            colunas.Where(c => c != null && Medida.Finito(c.BaseMm) && Medida.Finito(c.TopoMm) &&
                    c.TopoMm > c.BaseMm.Z && Medida.Positivo(c.DnMm))
                .Select(c=>new TrechoSanitario(c.BaseMm,new Ponto(c.BaseMm.X,c.BaseMm.Y,c.TopoMm),c.DnMm,0,
                    TipoTrechoSanitario.Ventilacao,c.Id)).ToArray();

        // Uma pendência por peça e coluna, com a menor distância entre os eixos.
        private static string[] AvisosDeAlcaNaColuna(IEnumerable<TrechoSanitario> alcas, TrechoSanitario[] colunas) =>
            alcas.SelectMany(a => colunas.Where(c => InterferenciaSanitaria.TemChoque(new[] { c, a }, 1)).Select(c => (Alca: a, Coluna: c)))
                .GroupBy(x => (x.Alca.PecaId, x.Coluna.PecaId))
                .Select(g => g.OrderBy(x => InterferenciaSanitaria.Distancia(x.Alca, x.Coluna)).First())
                .Select(x => AvisoDeAlcaNaColuna(x.Alca, x.Coluna)).ToArray();

        private static string AvisoDeAlcaNaColuna(TrechoSanitario alca, TrechoSanitario coluna)
        {
            // Arredondada para baixo, a distância fica menor que o mínimo também no texto.
            double distancia = Math.Floor(InterferenciaSanitaria.Distancia(alca, coluna) * 10) / 10;
            string medidas = $"passa a {TextoTracadoRamal.Numero(distancia)} mm do eixo da coluna de ventilação {coluna.PecaId}, " +
                $"e o mínimo é {TextoTracadoRamal.Numero((alca.DnMm + coluna.DnMm) / 2)} mm";
            return alca.PecaId.HasValue ? $"Alça da peça {alca.PecaId}: {medidas}. Afaste a peça ou monte essa ventilação à mão."
                : $"Alça do ramal comum: {medidas}. Monte essa ventilação à mão.";
        }

        private static List<TrechoSanitario> Seguir(Ponto inicio,int? peca,IReadOnlyList<TrechoSanitario> rede)
        {
            var caminho = new List<TrechoSanitario>();
            while (true)
            {
                var proximos = rede.Where(t => t.PecaId == peca && t.InicioMm.Equals(inicio)).Take(2).ToArray();
                if (proximos.Length == 0) return caminho;
                if (proximos.Length != 1 || caminho.Contains(proximos[0])) return new List<TrechoSanitario>();
                caminho.Add(proximos[0]);
                inicio = proximos[0].FimMm;
            }
        }

        private static List<TrechoSanitario> Tracar(Tomada tomada, SaidaDeVentilacao forma,int sentido,TrechoSanitario receptora)
        {
            var original = tomada.Alca[0];
            var inicio = original.InicioMm;
            var eixo = tomada.Eixo;
            double h = Math.Sqrt(eixo.X*eixo.X + eixo.Y*eixo.Y);
            double x = eixo.X/h, y = eixo.Y/h, q = -eixo.Z/h;
            var lateral = new Ponto(-y,x,0);
            double lado = (original.FimMm.X-inicio.X)*lateral.X + (original.FimMm.Y-inicio.Y)*lateral.Y < 0 ? -1 : 1;
            var saida = new List<TrechoSanitario>();
            Ponto cursor = inicio;
            void Tubo(Ponto fim)
            {
                var t = original.ComEixo(cursor,fim);
                t.SaidaVentilacao = saida.Count == 0 ? forma : SaidaDeVentilacao.Original;
                saida.Add(t);
                cursor=fim;
            }
            var primeiroAlto = tomada.Ligacao.FirstOrDefault(t => Medida.Horizontal(t.InicioMm,t.FimMm) > Medida.Epsilon);
            double z = primeiroAlto?.InicioMm.Z ?? tomada.Alca.Last().FimMm.Z;
            // Pelo topo, a normal superior da seção real de um tubo com declividade avança q por mm de subida.
            double avanco = q;
            if (forma != SaidaDeVentilacao.PeloTopo)
            {
                double corrida = Medida.Horizontal(inicio,original.FimMm);
                if (corrida < Medida.Epsilon) corrida=Math.Min(250,(z-inicio.Z)/2);
                if (corrida < original.DnMm || z-inicio.Z-corrida < original.DnMm) return null;
                // Projeção horizontal unitária perpendicular ao tronco em 3D para uma subida a 45°.
                double transversal=sentido*lado*Math.Sqrt(Math.Max(0,1-q*q));
                Tubo(new Ponto(inicio.X+corrida*(q*x+transversal*lateral.X),
                    inicio.Y+corrida*(q*y+transversal*lateral.Y), inicio.Z+corrida));
                avanco = 0;
            }
            var pe = cursor;
            Ponto Alto(double cota) => new Ponto(pe.X+(cota-pe.Z)*avanco*x, pe.Y+(cota-pe.Z)*avanco*y, cota);
            if (tomada.Ligacao.Count == 0)
            {
                Tubo(Alto(z));
                return saida;
            }
            if (primeiroAlto == null) return null;
            var alvo = tomada.Ligacao.Last().FimMm;
            double distancia = Medida.Horizontal(Alto(z),alvo);
            if (alvo.Z-z > distancia+Medida.Epsilon)
            {
                // Coluna mais perto: a inflexão sobe (a NBR 8160, 4.3.16, só a limita por baixo) até a diagonal de 45° chegar
                // à mesma cota. Pelo topo o tubo avança ao subir: t é a raiz menor de (H - t)² = |w - t·avanco·eixo|².
                double wx=alvo.X-pe.X, wy=alvo.Y-pe.Y, H=alvo.Z-pe.Z, a=1-avanco*avanco, b=H-avanco*(wx*x+wy*y);
                z = pe.Z+(b-Math.Sqrt(Math.Max(0,b*b-a*(H*H-wx*wx-wy*wy))))/a;
                distancia = Medida.Horizontal(Alto(z),alvo);
            }
            Tubo(Alto(z));
            // A coluna receptora fica fora do ensaio de choque em Propor: a alça não pode encostar nela, e o tubo vertical
            // guarda o afastamento mínimo do roteador.
            if (saida.Any(t => InterferenciaSanitaria.TemChoque(new[] { receptora,t },1)) || distancia <
                EncaminhamentoVentilacao.AfastamentoMinimo(tomada.Alca.Last().DnMm,receptora.DnMm)-Medida.Epsilon) return null;
            // Conservar coluna, cota de ligação e altura da primeira inflexão acima dos aparelhos.
            double diagonal = Math.Min(distancia,(alvo.Z-z-0.01*distancia)/0.99);
            if (distancia-diagonal < original.DnMm)
            {
                // Sem lugar para o trecho a 1%, diagonal única de 45°. A inflexão não desce: a chegada fica onde estava,
                // se a inflexão subiu, ou sobe o que falta.
                diagonal = distancia;
                alvo = new Ponto(alvo.X,alvo.Y,z+distancia);
            }
            if (diagonal < original.DnMm) return null;
            if (distancia-diagonal > Medida.Epsilon)
            {
                double fracao=diagonal/distancia;
                Tubo(new Ponto(alvo.X+(cursor.X-alvo.X)*fracao, alvo.Y+(cursor.Y-alvo.Y)*fracao, alvo.Z-diagonal));
            }
            Tubo(alvo);
            return saida;
        }
    }
}
