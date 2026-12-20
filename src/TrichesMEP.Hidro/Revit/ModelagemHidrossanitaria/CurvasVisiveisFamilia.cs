using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    // O exportador entrega primeiro as curvas da instância, inclusive as ocultas. Só os pares
    // de pontos que ele entrega na saída visível podem autorizar um trecho na prévia.
    internal sealed class CurvasVisiveisFamilia
    {
        private const double Desvio = 0.10 / Medida.MmPorPe; // flecha máxima das subdivisões, em pés
        private const double Tolerancia = 0.22 / Medida.MmPorPe; // associação tridimensional da extremidade
        private const double Celula = 75 / Medida.MmPorPe;
        private readonly XYZ _horizontal, _vertical, _normal;
        private readonly Dictionary<string,Tracado> _tracados = new Dictionary<string,Tracado>();
        private readonly List<(XYZ Centro, double Raio, Tracado Curva)> _circulosDaVista = new List<(XYZ,double,Tracado)>();
        internal bool TemCirculosDaVista => _circulosDaVista.Count > 0;
        private readonly Dictionary<(int X,int Y),List<(Tracado Real,Tracado Plano)>> _grade =
            new Dictionary<(int,int),List<(Tracado,Tracado)>>();
        private readonly List<(Tracado Real,Tracado Plano)> _extensos = new List<(Tracado,Tracado)>();

        internal CurvasVisiveisFamilia(XYZ horizontal, XYZ vertical)
        {
            _horizontal = horizontal.Normalize();
            _vertical = vertical.Normalize();
            _normal = _horizontal.CrossProduct(_vertical).Normalize();
        }
        private XYZ NoPlano(XYZ p) => p - _normal*p.DotProduct(_normal);
        private (int X,int Y) Indice(XYZ p) => ((int)Math.Floor(p.DotProduct(_horizontal)/Celula), (int)Math.Floor(p.DotProduct(_vertical)/Celula));
        internal void RegistrarSimbolos(GeometryElement geometria, Transform t, Document doc)
        {
            if (geometria == null) return;
            foreach (var objeto in geometria)
            {
                if (objeto is Curve curva)
                {
                    var tracado = RegistrarCurva(curva, t);
                    if (tracado != null && CirculoNoPlano(curva, t, out var centro, out double raio))
                        _circulosDaVista.Add((centro, raio, tracado));
                }
                if (objeto is GeometryInstance aninhada)
                    using (var identidade = aninhada.GetSymbolGeometryId())
                    {
                        // A geometria nativa do CAD continua sendo exportada por HLR; seus círculos
                        // não são símbolos gráficos completos da família.
                        if (identidade != null && doc.GetElement(identidade.SymbolId) is FamilySymbol)
                            RegistrarSimbolos(aninhada.GetSymbolGeometry(), t.Multiply(aninhada.Transform), doc);
                    }
            }
        }

        private bool CirculoNoPlano(Curve curva, Transform t, out XYZ centro, out double raio)
        {
            centro = null;
            raio = 0;
            if (!(curva is Arc arco) || (arco.IsBound && Math.Abs(arco.GetEndParameter(1)-arco.GetEndParameter(0)-2*Math.PI) > 1e-8) ||
                Math.Abs(t.OfVector(arco.Normal).Normalize().DotProduct(_normal)) < 1 - 1e-10) return false;
            centro = t.OfPoint(arco.Center);
            raio = arco.Radius * t.Scale;
            return true;
        }

        // Curvas de modelo independentes da vista não podem servir de símbolo 2D completo.
        // A comparação projetada também exclui uma curva modelada em outra altura.
        internal void ExcluirCirculosDeModelo(GeometryElement geometria, Transform t)
        {
            if (geometria == null || !TemCirculosDaVista) return;
            foreach (var objeto in geometria)
            {
                if (objeto is Curve curva && CirculoNoPlano(curva, t, out var centro, out double raio))
                    _circulosDaVista.RemoveAll(c => Math.Abs(c.Raio-raio) <= Tolerancia && NoPlano(c.Centro-centro).GetLength() <= Tolerancia);
                else if (objeto is GeometryInstance gi)
                    ExcluirCirculosDeModelo(gi.GetSymbolGeometry(), t.Multiply(gi.Transform));
            }
        }

        internal void Registrar(Curve curva, Transform t) => RegistrarCurva(curva, t);

        private Tracado RegistrarCurva(Curve curva, Transform t)
        {
            if (curva == null || (!curva.IsBound && !curva.IsCyclic)) return null;
            double a = curva.IsBound ? curva.GetEndParameter(0) : 0;
            double b = curva.IsBound ? curva.GetEndParameter(1) : curva.Period;
            XYZ Avaliar(double u) => t.OfPoint(curva.Evaluate(a + (b-a)*u, false));
            var p = Avaliar(0); var q = Avaliar(1);
            bool reta = curva is Line;
            // Uma mesma aresta pode chegar pelos dois lados de uma face e em mais de uma passagem.
            string chave = p + "|" + (reta ? "" : Avaliar(0.25) + "|" + Avaliar(0.5) + "|" + Avaliar(0.75)) + "|" + q;
            if (_tracados.TryGetValue(chave,out var anterior)) return anterior;
            var pontos = new List<XYZ> { p };
            void Dividir(double u, XYZ inicio, double v, XYZ fim, int nivel)
            {
                double meio = (u+v)/2;
                var m = Avaliar(meio);
                // Quarto e três quartos detectam inflexões de splines com ponto médio sobre a corda.
                if (nivel < 12 && (Distancia(m,inicio,fim) > Desvio || Distancia(Avaliar((u+meio)/2),inicio,fim) > Desvio ||
                    Distancia(Avaliar((meio+v)/2),inicio,fim) > Desvio))
                { Dividir(u,inicio,meio,m,nivel+1); Dividir(meio,m,v,fim,nivel+1); }
                else pontos.Add(fim);
            }
            if (reta) pontos.Add(q);
            else
                for (int i=0;i<4;i++) Dividir(i/4d,pontos[pontos.Count-1],(i+1)/4d,i==3?q:Avaliar((i+1)/4d),0);
            var par=(new Tracado(pontos,reta),new Tracado(pontos.Select(NoPlano).ToList(),reta));
            _tracados.Add(chave,par.Item1);
            var indices=pontos.Select(Indice).ToArray();
            int x0=indices.Min(i=>i.X)-1, x1=indices.Max(i=>i.X)+1, y0=indices.Min(i=>i.Y)-1, y1=indices.Max(i=>i.Y)+1;
            if ((long)(x1-x0+1)*(y1-y0+1)>256) { _extensos.Add(par); return par.Item1; }
            for (int x=x0;x<=x1;x++)
            for (int y=y0;y<=y1;y++)
            {
                if (!_grade.TryGetValue((x,y),out var lista)) _grade.Add((x,y),lista=new List<(Tracado,Tracado)>());
                lista.Add(par);
            }
            return par.Item1;
        }

        private List<XYZ> SimboloCircularInteiro(XYZ a, XYZ b, IEnumerable<Tracado> candidatos)
        {
            var centro = (a+b)/2;
            double raio = a.DistanceTo(b)/2;
            Tracado anel = null;
            foreach (var c in _circulosDaVista)
            {
                if (c.Centro.DistanceTo(centro) > Tolerancia || Math.Abs(c.Raio-raio) > Tolerancia) continue;
                // O exportador forneceu a origem paramétrica do próprio símbolo e seu antípoda;
                // uma corda qualquer de uma aresta circular não autoriza recuperar a volta.
                if (Math.Min(a.DistanceTo(c.Curva.Pontos[0]), b.DistanceTo(c.Curva.Pontos[0])) > Tolerancia) continue;
                if (anel != null && !ReferenceEquals(anel,c.Curva) && !Equivalentes(anel.Pontos,c.Curva.Pontos)) return null;
                anel = c.Curva;
            }
            if (anel == null) return null;
            foreach (var c in candidatos)
            {
                if (ReferenceEquals(anel,c) || !c.Abrange(a) || !c.Abrange(b) || !c.Localizar(a,out _) || !c.Localizar(b,out _)) continue;
                if (c.Reta || !Equivalentes(anel.Pontos,c.Pontos)) return null;
            }
            return anel.Pontos;
        }

        internal int Refinar(List<XYZ> visiveis, HashSet<int> inteirasComDoisVertices, out int circulosCompletos)
        {
            var saida = new List<XYZ>(visiveis.Count);
            int alterados = 0;
            circulosCompletos = 0;
            for (int i=0;i+1<visiveis.Count;i+=2)
            {
                var a=visiveis[i]; var b=visiveis[i+1];
                var candidatos = _grade.TryGetValue(Indice(a),out var celula) ? celula.Concat(_extensos) : _extensos;
                bool encontrada = false;
                var melhor = inteirasComDoisVertices.Contains(i) ? SimboloCircularInteiro(a,b,candidatos.Select(c=>c.Real)) : null;
                if (melhor != null) circulosCompletos++;
                else melhor=Escolher(candidatos.Select(c=>c.Real),a,b,out encontrada);
                // Alguns estilos entregam os contornos de várias alturas na mesma profundidade do desenho.
                // Só usar a projeção se não existir correspondência 3D e se a forma for única nessa vista.
                if (melhor==null&&!encontrada)
                {
                    var pa=NoPlano(a); var pb=NoPlano(b);
                    melhor=Escolher(candidatos.Select(c=>c.Plano),pa,pb,out _);
                    if (melhor!=null)
                    {
                        for (int k=1;k<melhor.Count-1;k++)
                        {
                            double f=Fracao(melhor[k],pa,pb);
                            melhor[k]+=_normal*((1-f)*a.DotProduct(_normal)+f*b.DotProduct(_normal));
                        }
                        melhor[0]=a; melhor[melhor.Count-1]=b;
                    }
                }
                if (melhor==null) { saida.Add(a); saida.Add(b); continue; }
                alterados++;
                for(int j=1;j<melhor.Count;j++){saida.Add(melhor[j-1]);saida.Add(melhor[j]);}
            }
            if(alterados>0){visiveis.Clear();visiveis.AddRange(saida);}
            return alterados;
        }

        private static List<XYZ> Escolher(IEnumerable<Tracado> candidatos, XYZ a, XYZ b, out bool encontrada)
        {
            encontrada=false;
            List<XYZ> melhor=null;
            foreach (var original in candidatos)
            {
                if (!original.Abrange(a) || !original.Abrange(b) || !original.Localizar(a,out var u) || !original.Localizar(b,out var v)) continue;
                // Uma reta real ou duas curvas diferentes entre os mesmos extremos tornam o trecho ambíguo.
                encontrada=true;
                if (original.Reta) return null;
                var trecho=original.Intervalo(u,v,a,b);
                if (trecho==null) return null;
                if (melhor!=null && !Equivalentes(melhor,trecho)) return null;
                melhor=trecho;
            }
            return melhor;
        }

        private static double Fracao(XYZ p, XYZ a, XYZ b)
        {
            var v=b-a; double d=v.DotProduct(v);
            return d<1e-18?0:Math.Max(0,Math.Min(1,(p-a).DotProduct(v)/d));
        }
        private static double Distancia(XYZ p, XYZ a, XYZ b) => p.DistanceTo(a+Fracao(p,a,b)*(b-a));
        private static bool Equivalentes(List<XYZ> a,List<XYZ> b)
        {
            bool Segue(List<XYZ> pontos,List<XYZ> linha) => pontos.All(p => Enumerable.Range(1,linha.Count-1)
                .Any(i=>Distancia(p,linha[i-1],linha[i])<=Tolerancia));
            return Segue(a,b)&&Segue(b,a);
        }

        private sealed class Tracado
        {
            internal readonly bool Reta;
            private readonly List<XYZ> _p;
            internal List<XYZ> Pontos => _p;
            private readonly XYZ _min,_max;
            private readonly double[] _curso;
            private readonly bool _fechada;
            internal Tracado(List<XYZ> p,bool reta)
            {
                _p=p;Reta=reta;
                _min=new XYZ(p.Min(v=>v.X)-Tolerancia,p.Min(v=>v.Y)-Tolerancia,p.Min(v=>v.Z)-Tolerancia);
                _max=new XYZ(p.Max(v=>v.X)+Tolerancia,p.Max(v=>v.Y)+Tolerancia,p.Max(v=>v.Z)+Tolerancia);
                _curso=new double[p.Count];
                for(int i=1;i<p.Count;i++)_curso[i]=_curso[i-1]+p[i-1].DistanceTo(p[i]);
                _fechada=p[0].DistanceTo(p[p.Count-1])<1e-8;
            }
            internal bool Abrange(XYZ p) => p.X>=_min.X && p.X<=_max.X && p.Y>=_min.Y && p.Y<=_max.Y && p.Z>=_min.Z && p.Z<=_max.Z;
            internal bool Localizar(XYZ p,out double u)
            {
                double menor=Tolerancia;u=-1;
                for(int i=1;i<_p.Count;i++)
                {
                    var a=_p[i-1];var b=_p[i];double f=Fracao(p,a,b);double d=p.DistanceTo(a+f*(b-a));
                    if(d>menor)continue;
                    menor=d;u=_curso[i-1]+f*(_curso[i]-_curso[i-1]);
                }
                return u>=0;
            }
            internal List<XYZ> Intervalo(double u,double v,XYZ a,XYZ b)
            {
                double perimetro=_curso[_curso.Length-1];
                double delta=v-u;
                if(_fechada && Math.Abs(delta)>perimetro/2)delta-=Math.Sign(delta)*perimetro;
                // Uma corda isolada não autoriza completar o arco maior nem escolher entre dois semicírculos.
                if((_fechada && Math.Abs(Math.Abs(delta)-perimetro/2)<Tolerancia) || Math.Abs(delta)>1.65*a.DistanceTo(b))return null;
                int sentido=Math.Sign(delta);
                var internos=new List<(double D,XYZ P)>();
                int fim=_fechada?_p.Count-1:_p.Count;
                for(int i=0;i<fim;i++)
                {
                    double d=sentido*(_curso[i]-u);
                    if(_fechada&&d<0)d+=perimetro;
                    if(d>1e-8&&d<Math.Abs(delta)-1e-8)internos.Add((d,_p[i]));
                }
                if(internos.Count==0 || internos.All(p=>Distancia(p.P,a,b)<Desvio))return null;
                var trecho=new List<XYZ>{a};trecho.AddRange(internos.OrderBy(p=>p.D).Select(p=>p.P));trecho.Add(b);
                return trecho;
            }
        }
    }
}
