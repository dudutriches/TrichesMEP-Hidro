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
            var tomadas = new List<Tomada>();
            foreach (var no in topologia.Nos.Where(n => n.Ventilacao))
            {
                var eixo = no.Portas[1].Direcao;
                // Numa descida a 45° ou mais, uma junção orientada para cima pode ter outra geometria.
                if (Math.Abs(eixo.Z) >= 1 / Math.Sqrt(2)-1e-8) continue;
                var primeiro = baseLocal.Trechos[topologia.Segmentos[no.Portas[2].IndiceSegmento].IndiceOrigem];
                var alca = Seguir(primeiro.InicioMm, primeiro.PecaId, esperas);
                if (alca.Count == 0 || alca.Count > 2 || alca.Any(t => t.FimMm.Z <= t.InicioMm.Z)) continue;
                bool vertical = RotaRamal.Horizontal(primeiro.InicioMm, primeiro.FimMm) < Medida.Epsilon;
                if (alca.Count == 1 ? !vertical : vertical ||
                    RotaRamal.Horizontal(alca[1].InicioMm, alca[1].FimMm) >= Medida.Epsilon) continue;
                var ligacao = Seguir(alca.Last().FimMm, primeiro.PecaId, prolongamentos);
                // Uma boca explícita na própria espera já tem posição e direção prescritas pelo modelo.
                if (baseLocal.DestinosAtendidos.Any(d => d.Rede == TipoTrechoSanitario.Ventilacao &&
                    d.PontoMm.Equals(alca.Last().FimMm))) continue;
                tomadas.Add(new Tomada { Eixo=eixo, Alca=alca, Ligacao=ligacao,
                    Original=vertical ? SaidaDeVentilacao.PeloTopo : SaidaDeVentilacao.TeInclinadoComJoelho45 });
            }
            if (tomadas.Count == 0) return new[] { encaminhada };

            var volumes = colunas.Where(c => c != null && Medida.Finito(c.BaseMm) && Medida.Finito(c.TopoMm) &&
                    c.TopoMm > c.BaseMm.Z && Medida.Positivo(c.DnMm))
                .Select(c=>new TrechoSanitario(c.BaseMm,new Ponto(c.BaseMm.X,c.BaseMm.Y,c.TopoMm),c.DnMm,0,
                    TipoTrechoSanitario.Ventilacao,c.Id)).ToArray();
            var resultados = new List<AlternativaSanitaria>();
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
                    break;
                }
            }
            // Preservar os arranjos mistos do executivo e o traçado que já tinha uma passagem viável.
            if (resultados.Count == 0 || tomadas.Any(t => t.Original != tomadas[0].Original) ||
                !resultados.Any(r => r.Trechos.Any(t => t.SaidaVentilacao == tomadas[0].Original)))
                resultados.Add(encaminhada);
            return resultados;

            AlternativaSanitaria Propor(SaidaDeVentilacao forma,int lado)
            {
                var trocas = new Dictionary<TrechoSanitario,List<TrechoSanitario>>();
                var retirar = new HashSet<TrechoSanitario>();
                foreach (var tomada in tomadas)
                {
                    var nova = Tracar(tomada, forma,lado);
                    if (nova == null) return null;
                    int? alvo = receptores.TryGetValue(tomada.Alca.Last(),out var id) ? id : (int?)null;
                    if (volumes.Any(coluna => coluna.PecaId!=alvo && nova.Any(t =>
                        InterferenciaSanitaria.TemChoque(new[] { coluna,t },1)))) return null;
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
                var nome = forma == SaidaDeVentilacao.PeloTopo ? "Alça pelo topo" : "Alça com tê inclinado + joelho de 45°";
                return new AlternativaSanitaria(encaminhada.Nome + " · " + nome, trechos, encaminhada.Pendencias.ToList())
                {
                    DestinosAtendidos=encaminhada.DestinosAtendidos, DeficitBolsasMm=baseLocal.DeficitBolsasMm,
                    ReducaoNaJuncao=baseLocal.ReducaoNaJuncao
                };
            }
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

        private static List<TrechoSanitario> Tracar(Tomada tomada, SaidaDeVentilacao forma,int sentido)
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
            var primeiroAlto = tomada.Ligacao.FirstOrDefault(t => RotaRamal.Horizontal(t.InicioMm,t.FimMm) > Medida.Epsilon);
            double z = primeiroAlto?.InicioMm.Z ?? tomada.Alca.Last().FimMm.Z;
            if (forma == SaidaDeVentilacao.PeloTopo)
            {
                // Normal superior da seção real de um tubo com declividade.
                double dz=z-inicio.Z;
                Tubo(new Ponto(inicio.X+dz*q*x,inicio.Y+dz*q*y,z));
            }
            else
            {
                double corrida = RotaRamal.Horizontal(inicio,original.FimMm);
                if (corrida < Medida.Epsilon) corrida=Math.Min(250,(z-inicio.Z)/2);
                if (corrida < original.DnMm || z-inicio.Z-corrida < original.DnMm) return null;
                // Projeção horizontal unitária perpendicular ao tronco em 3D para uma subida a 45°.
                double transversal=sentido*lado*Math.Sqrt(Math.Max(0,1-q*q));
                Tubo(new Ponto(inicio.X+corrida*(q*x+transversal*lateral.X),
                    inicio.Y+corrida*(q*y+transversal*lateral.Y), inicio.Z+corrida));
                Tubo(new Ponto(cursor.X,cursor.Y,z));
            }
            if (tomada.Ligacao.Count == 0) return saida;
            if (primeiroAlto == null) return null;
            var alvo = tomada.Ligacao.Last().FimMm;
            double distancia = RotaRamal.Horizontal(cursor,alvo), subida = alvo.Z-z;
            if (distancia < Medida.Epsilon || subida <= 0 || subida > distancia + Medida.Epsilon) return null;
            // Conservar coluna, cota de ligação e altura da primeira inflexão acima dos aparelhos.
            double diagonal = Math.Min(distancia,(subida-0.01*distancia)/0.99);
            if (diagonal < original.DnMm) return null;
            if (distancia-diagonal > Medida.Epsilon)
            {
                if (distancia-diagonal < original.DnMm) return null;
                double fracao=diagonal/distancia;
                Tubo(new Ponto(alvo.X+(cursor.X-alvo.X)*fracao, alvo.Y+(cursor.Y-alvo.Y)*fracao, alvo.Z-diagonal));
            }
            Tubo(alvo);
            return saida;
        }
    }
}
