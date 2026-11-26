using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        /// <summary>Rumo de montagem em planta, nos oito raios da boca funcional mais próxima da indicação.</summary>
        public static Ponto RumoDeMontagem(IReadOnlyList<PecaSanitaria> pecas, Ponto indicado)
            => RumoDeMontagem(pecas, indicado, out _);

        internal static Ponto? ResolverRumoLivre(IReadOnlyList<PecaSanitaria> pecas,
            IReadOnlyList<DestinoSanitario> destinos, Ponto? indicado)
        {
            if (!indicado.HasValue) return null;
            if (destinos == null || destinos.Count == 0) return RumoDeMontagem(pecas, indicado.Value);
            var redesAtendidas = new HashSet<TipoTrechoSanitario>(destinos.Where(d => d != null).Select(d => d.Rede));
            var livres = pecas?.Where(p => p == null || !redesAtendidas.Contains(Rede(p))).ToArray();
            return livres?.Length == 0 ? (Ponto?)null : RumoDeMontagem(livres, indicado.Value);
        }

        public static Ponto RumoDeMontagem(IReadOnlyList<PecaSanitaria> pecas, Ponto indicado, out bool gradesDiferentes)
        {
            var rumo = NormalizarRumo(indicado).Value;
            if (pecas == null || pecas.Any(p => p == null))
                throw new ArgumentException("Seleção de aparelhos inválida.");
            var caixas = pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).ToArray();
            var ligadas = new HashSet<int>(caixas
                .SelectMany(p => p.Entradas ?? Array.Empty<EntradaCaixaSanitaria>())
                .SelectMany(e => e.FontesLigadas ?? Array.Empty<int>()));
            const double passo = Math.PI / 4;
            double solicitado = Math.Atan2(rumo.Y, rumo.X);
            var raios = new List<(double Angulo, double Erro, PecaSanitaria Peca)>();
            foreach (var p in pecas)
            {
                if (ligadas.Contains(p.Id) || PrecisaDeCaixa(p,caixas) || !(p.DirecaoSaida is Ponto eixo) || !Medida.Finito(eixo)) continue;
                double xy = Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y);
                // Mesmo intervalo de boca horizontal da busca de ramais, incluindo saídas com 2% de queda.
                if (xy < 1e-9 || Math.Abs(eixo.Z) > .03 * xy) continue;
                double baseAngular = Math.Atan2(eixo.Y, eixo.X);
                // Na bissetriz dos dois raios, escolhe o anti-horário também ao atravessar ±180°.
                double oitavos = Math.Floor((solicitado - baseAngular) / passo + .5 + 1e-12);
                double angulo = baseAngular + oitavos * passo;
                raios.Add((angulo, Math.Abs(angulo - solicitado), p));
            }
            gradesDiferentes = false;
            if (raios.Count == 0) return rumo;
            double referencia = raios[0].Angulo;
            gradesDiferentes = raios.Any(r => Math.Abs(Math.Sin(4 * (r.Angulo - referencia))) > 1e-7);
            var melhor = raios.OrderBy(r => Math.Round(r.Erro, 12))
                .ThenByDescending(r => r.Peca.Tipo == TipoPecaSanitaria.CaixaSifonada)
                .ThenByDescending(r => r.Peca.DnMm).ThenBy(r => r.Peca.Id).First();
            return new Ponto(Math.Cos(melhor.Angulo), Math.Sin(melhor.Angulo), 0);
        }

        private static Ponto? NormalizarRumo(Ponto? valor)
        {
            if(!valor.HasValue) return null;
            var v=valor.Value;
            double escala=Math.Max(Math.Abs(v.X),Math.Abs(v.Y));
            if(!Medida.Finito(v) || escala==0 || Math.Abs(v.Z)>1e-9*escala)
                throw new ArgumentException("O rumo de saída exige uma direção horizontal diferente de zero.");
            double x=v.X/escala, y=v.Y/escala, modulo=Math.Sqrt(x*x+y*y);
            return new Ponto(x/modulo,y/modulo,0);
        }

        private static IEnumerable<double> EixosParaSaida(Ponto rumo)
        {
            double eixo=Math.Atan2(rumo.Y,rumo.X);
            foreach(int passos in new[]{0,1,-1,2,-2}) yield return eixo+passos*Math.PI/4;
        }

        // Prolongar a saída horizontal antes de girar permite separar as junções das peças próximas.
        private static IEnumerable<List<TrechoSanitario>> VariarSaidaDasPecas(PecaSanitaria[] pecas,
            Dictionary<PecaSanitaria,double> cargas,List<TrechoSanitario> fixas,TipoTrechoSanitario rede,int lado,Ponto rumo)
        {
            foreach(int reserva in new[]{4,6,8})
            foreach(double eixo in EixosParaSaida(rumo))
            foreach(bool compacto in new[]{true,false})
            {
                var trechos=new List<TrechoSanitario>(fixas);
                try { TracarGrupo(pecas,cargas,lado,0,rede,trechos,compacto,eixo,true,true,reserva); }
                catch(ArgumentException) { continue; }
                yield return trechos;
            }
        }

        // Mantém o eixo passante da junção (ou da tomada de circuito) antes da primeira curva.
        // A extensão final é de estudo, independente da distância do clique na vista.
        private static bool TentarOrientarSaida(List<TrechoSanitario> trechos,TipoTrechoSanitario tipo,Ponto rumo)
        {
            int indice=trechos.FindLastIndex(t=>t.Tipo==tipo && !t.PecaId.HasValue);
            if(indice<0) throw new ArgumentException($"A rede {tipo} não tem ponta livre para orientar.");
            var t=trechos[indice];
            double x=t.FimMm.X-t.InicioMm.X, y=t.FimMm.Y-t.InicioMm.Y;
            double horizontal=Math.Sqrt(x*x+y*y), declive=DeclividadeRamal.MinimoUsual(t.DnMm);
            if(horizontal<=Medida.Epsilon) return false;
            double diferenca=Math.Atan2(x*rumo.Y-y*rumo.X,x*rumo.X+y*rumo.Y);
            if(Math.Abs(diferenca)<1e-9) return true;
            int passos=(int)Math.Round(diferenca/(Math.PI/4));
            if(passos==0 || Math.Abs(passos)>2 || Math.Abs(diferenca-passos*Math.PI/4)>Math.PI/720) return false;
            // Cada perna progride para o semiplano indicado. Um eixo que exigiria voltar
            // ou mudar de plano para usar uma peça de ângulo arbitrário é descartado.
            double angulo=Math.Atan2(y,x);
            double giro=Math.Sign(passos)*Math.PI/4;
            var inicio=t.InicioMm;
            trechos.RemoveAt(indice);
            for(int i=0;i<Math.Abs(passos);i++)
            {
                var curva=Avancar(inicio,Math.Cos(angulo+i*giro),Math.Sin(angulo+i*giro),2.5*t.DnMm,declive);
                trechos.Insert(indice++,new TrechoSanitario(inicio,curva,t.DnMm,t.Uhc,t.Tipo,null));
                inicio=curva;
            }
            var fim=Avancar(inicio,rumo.X,rumo.Y,Math.Max(4*t.DnMm,horizontal),declive);
            trechos.Insert(indice,new TrechoSanitario(inicio,fim,t.DnMm,t.Uhc,t.Tipo,null));
            return true;
        }

        internal static (int JuncoesInvertidas,int Primeiro,double Segundo,int Terceiro,double Quarto) CustoParaEscolha(
            IReadOnlyList<TrechoSanitario> trechos,IReadOnlyList<PecaSanitaria> pecas,bool priorizarDrenagem,
            IReadOnlyList<DestinoSanitario> destinosDaSaidaLivre=null)
        {
            if(!priorizarDrenagem)
            {
                var c=CustoDeRota(trechos,pecas);
                return (0,c.Desvios,c.CurvasCaixa,c.CurvasTotais,c.Comprimento);
            }
            var rede=TopologiaConexoesSanitarias.Analisar(trechos);
            // Na junção, as portas são montante, jusante e lateral. Catálogos podem admitir
            // uma derivação maior que a entrada passante. Prefira o tronco contínuo quando
            // o rumo for livre e houver outra candidata para a mesma saída.
            int invertidas=destinosDaSaidaLivre==null ? 0 : rede.Nos.Count(n=>!n.Ventilacao && n.Portas.Count==3 &&
                n.Portas[0].Tipo!=TipoTrechoSanitario.Ventilacao && n.Portas[2].DnMm-n.Portas[0].DnMm>TracadoRamal.ToleranciaDeDnMm &&
                !destinosDaSaidaLivre.Any(d=>d.Rede==n.Portas[0].Tipo));
            // Contar também as junções e transições. Uma reta curta com duas reduções
            // pode gastar mais peças que um percurso ligeiramente mais longo com um joelho.
            int conexoesDrenagem = rede.Nos.Count(n => n.Portas.All(p => p.Tipo != TipoTrechoSanitario.Ventilacao));
            var caixas = new HashSet<int>(pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).Select(p => p.Id));
            int joelhosCaixa = rede.Nos.Count(n => n.Tipo == TipoConexaoSanitaria.Joelho &&
                n.Portas.Any(p => p.Tipo == TipoTrechoSanitario.Esgoto && p.PecaId.HasValue && caixas.Contains(p.PecaId.Value)));
            double comprimento = trechos.Sum(t => Comprimento(t.InicioMm,t.FimMm));
            return (invertidas,rede.Nos.Count,conexoesDrenagem,joelhosCaixa,Math.Round(comprimento,1));
        }
    }
}
