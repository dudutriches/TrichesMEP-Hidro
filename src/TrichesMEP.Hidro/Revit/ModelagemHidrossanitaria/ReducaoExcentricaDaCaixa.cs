using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class ReducaoExcentricaDaCaixa
    {
        static Pipe Auxiliar(Document doc, Pipe modelo, XYZ inicio, XYZ fim)
        {
            var sistema = LeituraDeTubo.Sistema(modelo);
            var t = Pipe.Create(doc,sistema.Id,modelo.GetTypeId(),modelo.ReferenceLevel.Id,inicio,fim);
            t.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(modelo.Diameter);
            return t;
        }

        static FamilyInstance Corpo(Document doc, Pipe menor, Pipe maior, XYZ referencia, XYZ rumo)
        {
            // A preferência de transições é resolvida pelo próprio Revit com os dois PipeTypes e DNs da montagem.
            var ensaio = referencia+8*XYZ.BasisZ;
            var a = Auxiliar(doc,menor,ensaio-rumo*3,ensaio);
            var b = Auxiliar(doc,maior,ensaio,ensaio+rumo*3);
            doc.Regenerate();
            FamilyInstance modelo;
            try { modelo = doc.Create.NewTransitionFitting(ConexoesDaPrevia.Ponta(a,ensaio),ConexoesDaPrevia.Ponta(b,ensaio)); }
            catch (Autodesk.Revit.Exceptions.ApplicationException e) { throw new InvalidOperationException("Redução de catálogo. "+e.Message,e); }
            doc.Regenerate();
            var ids = ElementTransformUtils.CopyElement(doc,modelo.Id,2*XYZ.BasisZ);
            var copia = ids.Select(doc.GetElement).OfType<FamilyInstance>().Single(f => f.GetTypeId()==modelo.GetTypeId());
            doc.Delete(new[] {a.Id,b.Id,modelo.Id});
            doc.Regenerate();
            return copia;
        }

        static void Mover(Pipe tubo, XYZ a, XYZ b)
        {
            var local = (LocationCurve)tubo.Location;
            local.Curve = Line.CreateBound(a,b);
        }

        static void AjustarVentilacao(TopologiaConexoesSanitarias topologia, Pipe[] tubos, int primeiro, XYZ inicio, XYZ fim)
        {
            var cadeia = new List<int>{primeiro};
            var fonte = topologia.Segmentos[primeiro].Trecho.PecaId;
            var pontos = new List<XYZ>{topologia.Segmentos[primeiro].Trecho.InicioMm.EmPes()};
            while (true)
            {
                var ultimo = topologia.Segmentos[cadeia.Last()].Trecho;
                pontos.Add(ultimo.FimMm.EmPes());
                var proximos = Enumerable.Range(0,tubos.Length).Where(i => {
                    var t=topologia.Segmentos[i].Trecho;
                    return t.Tipo==TipoTrechoSanitario.Ventilacao && t.PecaId==fonte && t.InicioMm.Equals(ultimo.FimMm);
                }).ToArray();
                if (proximos.Length==0) break;
                if (proximos.Length!=1 || cadeia.Contains(proximos[0]))
                    throw new InvalidOperationException("A tomada medida requer um caminho único até a extremidade da ventilação.");
                cadeia.Add(proximos[0]);
            }
            double Horizontal(XYZ v) => Math.Sqrt(v.X*v.X+v.Y*v.Y);
            var novos=pontos.ToArray();
            novos[0]=inicio;
            if (cadeia.Count>1)
            {
                novos[1]=fim;
                int ajuste=Enumerable.Range(1,cadeia.Count-1).OrderByDescending(i=>Horizontal(pontos[i+1]-pontos[i])).First();
                var delta=new XYZ(fim.X-pontos[1].X,fim.Y-pontos[1].Y,0);
                for (int i=2;i<=ajuste;i++) novos[i]=pontos[i]+delta;
                // Absorver a diferença de planta na reta mais longa, conservando a cota e o centro da espera final.
                double original = Horizontal(pontos[ajuste+1]-pontos[ajuste]);
                if (ajuste>1 && original>.001 && (pontos[ajuste+1].Z-pontos[ajuste].Z)/original<.1)
                {
                    double queda=(pontos[ajuste+1].Z-pontos[ajuste].Z)/original;
                    var a=novos[ajuste]; var b=novos[ajuste+1];
                    novos[ajuste]=new XYZ(a.X,a.Y,b.Z-Horizontal(b-a)*Math.Max(.0101,queda));
                }
            }
            for (int i=0;i<cadeia.Count;i++)
            {
                if (tubos[cadeia[i]]==null) throw new InvalidOperationException("Falta um tubo da ventilação da caixa.");
                Mover(tubos[cadeia[i]],novos[i],novos[i+1]);
            }
        }
        static void Ligar(Connector tubo, Connector bolsa)
        {
            if (tubo.Origin.DistanceTo(bolsa.Origin)*Medida.MmPorPe>.5 || Math.Abs(Unidades.DnMm(tubo)-Unidades.DnMm(bolsa))>.5 ||
                tubo.CoordinateSystem.BasisZ.AngleTo(-bolsa.CoordinateSystem.BasisZ)>Math.PI/90)
                throw new InvalidOperationException("A bolsa da redução excêntrica não está alinhada ao tubo.");
            tubo.ConnectTo(bolsa);
        }

        static bool InverterLuva(Document doc, FamilyInstance familia)
        {
            var parametro = familia.LookupParameter("Inverter Sentido da Luva") ?? familia.LookupParameter("Inverter Sentido da Luva _ Somente Tê");
            if (parametro == null || parametro.IsReadOnly || parametro.StorageType != StorageType.Integer ||
                !parametro.Set(parametro.AsInteger()==0 ? 1 : 0)) return false;
            doc.Regenerate();
            return true;
        }

        static List<int> Tomada(Document doc, Pipe[] reais, XYZ ponto, TrechoSanitario[] trechos, Action<List<int>> conferir)
        {
            var eixos = reais.Select((t,i) =>
            {
                var pontas = LeituraDeTubo.Pontas(t).OrderBy(b => b.Origin.DistanceTo(ponto)).ToArray();
                var a = i==0 ? pontas[1].Origin : ponto;
                var b = i==0 ? ponto : pontas[1].Origin;
                return trechos[i].ComEixo(a.EmMm(),b.EmMm());
            }).ToArray();
            var local = TopologiaConexoesSanitarias.Analisar(eixos);
            var no = local.Nos.Single(n => n.Portas.Count==3);
            var adjacentes = no.Portas.Select(p => reais[p.IndiceSegmento]).ToArray();
            string ultima = null;
            string impedimentoFisico = null;
            foreach (var tentativa in JuncaoTemporaria.Tentativas(doc,no,adjacentes))
            {
                using (var ensaio = new SubTransaction(doc))
                {
                    ensaio.Start();
                    try
                    {
                        var tomada = JuncaoTemporaria.Criar(doc,adjacentes,no,tentativa);
                        doc.Regenerate();
                        var ids = ConexoesDaPrevia.ConferirLigacoes(tomada,adjacentes);
                        try { conferir(ids); }
                        catch (InvalidOperationException e)
                        {
                            impedimentoFisico=e.Message;
                            if (!InverterLuva(doc,tomada)) throw;
                            ids=ConexoesDaPrevia.ConferirLigacoes(tomada,adjacentes);
                            conferir(ids);
                        }
                        if (ensaio.Commit()==TransactionStatus.Committed) return ids;
                    }
                    catch (Exception e) when (e is Autodesk.Revit.Exceptions.ApplicationException || e is InvalidOperationException || e is ArgumentException)
                    {
                        ultima = e is InvalidOperationException ? e.Message : "O Revit não conseguiu assentar o tê nessas bocas.";
                        if (ensaio.GetStatus()==TransactionStatus.Started) ensaio.RollBack();
                    }
                }
            }
            throw new InvalidOperationException("Tomada da caixa na reta ajustada. "+(impedimentoFisico ?? ultima));
        }

        static IEnumerable<FamilyInstance> ComSubcomponentes(FamilyInstance familia)
        {
            yield return familia;
            foreach (var id in familia.GetSubComponentIds())
                if (familia.Document.GetElement(id) is FamilyInstance componente)
                    foreach (var sub in ComSubcomponentes(componente)) yield return sub;
        }

        static bool CaixasSeparadas(Tuple<Solid, Transform> a, Tuple<Solid, Transform> b)
        {
            XYZ[] Cantos(BoundingBoxXYZ caixa, Transform eixos) =>
                (from x in new[] { caixa.Min.X, caixa.Max.X } from y in new[] { caixa.Min.Y, caixa.Max.Y }
                 from z in new[] { caixa.Min.Z, caixa.Max.Z } select eixos.OfPoint(new XYZ(x, y, z))).ToArray();
            using (var caixaA = a.Item1.GetBoundingBox())
            using (var caixaB = b.Item1.GetBoundingBox())
            {
                var ta = a.Item2.Multiply(caixaA.Transform);
                var tb = b.Item2.Multiply(caixaB.Transform);
                var aa = Cantos(caixaA, ta);
                var bb = Cantos(caixaB, tb);
                var u = new[] { ta.BasisX, ta.BasisY, ta.BasisZ };
                var v = new[] { tb.BasisX, tb.BasisY, tb.BasisZ };
                // Três normais de cada caixa e os nove produtos vetoriais entre suas arestas.
                foreach (var direcao in u.Concat(v).Concat(from x in u from y in v select x.CrossProduct(y)))
                {
                    if (direcao.GetLength() < 1e-9) continue;
                    var eixo = direcao.Normalize();
                    var pa = aa.Select(eixo.DotProduct).ToArray();
                    var pb = bb.Select(eixo.DotProduct).ToArray();
                    if (pa.Max() + 1e-7 < pb.Min() || pb.Max() + 1e-7 < pa.Min()) return true;
                }
                return false;
            }
        }

        internal static void ConferirCorpos(FamilyInstance principal, IEnumerable<FamilyInstance> outras)
        {
            var colisao = ProcurarIntersecao(principal, outras, "O Revit não conseguiu comprovar a separação dos sólidos das famílias.");
            if (colisao.HasValue)
                throw new InvalidOperationException($"Os conjuntos {principal.Symbol.FamilyName} e {colisao.Value.Familia.Symbol.FamilyName} interceptam-se em {colisao.Value.Volume * Math.Pow(Medida.MmPorPe, 3):0.##} mm³.");
        }

        internal static bool HaSobreposicaoComprovada(FamilyInstance primeira, FamilyInstance segunda) =>
            ProcurarIntersecao(primeira, new[] { segunda },
                "O Revit não conseguiu verificar a separação entre o tampão e a junção. Confira a geometria das famílias ou aumente o comprimento A.").HasValue;

        private static (FamilyInstance Familia, double Volume)? ProcurarIntersecao(FamilyInstance principal,
            IEnumerable<FamilyInstance> outras, string mensagemInconclusiva)
        {
            bool inconclusivo = false;
            bool FalhaGeometrica(Exception e) => e is Autodesk.Revit.Exceptions.InvalidOperationException ||
                e is Autodesk.Revit.Exceptions.ArgumentException;
            using (var op = new Options { DetailLevel = ViewDetailLevel.Fine })
            {
                List<(Tuple<Solid, Transform> Original, Solid Modelo)> Corpos(FamilyInstance familia)
                {
                    var corpos = new List<(Tuple<Solid, Transform>, Solid)>();
                    foreach (var componente in ComSubcomponentes(familia))
                    {
                        try
                        {
                            foreach (var s in CorpoImplantacao.Solidos(componente.get_Geometry(op), Transform.Identity))
                            {
                                try
                                {
                                    if (Math.Abs(s.Item1.Volume) > 1e-10)
                                        corpos.Add((s, SolidUtils.CreateTransformed(s.Item1, s.Item2)));
                                }
                                catch (Exception e) when (FalhaGeometrica(e)) { corpos.Add((s, null)); }
                            }
                        }
                        catch (Exception e) when (FalhaGeometrica(e)) { inconclusivo = true; }
                    }
                    return corpos;
                }

                var um = Corpos(principal);
                try
                {
                    foreach (var outra in outras)
                    {
                        var dois = Corpos(outra);
                        try
                        {
                            if (um.Count == 0 || dois.Count == 0) inconclusivo = true;
                            foreach (var a in um) foreach (var b in dois)
                            {
                                try
                                {
                                    if (CaixasSeparadas(a.Original, b.Original)) continue;
                                }
                                catch (Exception e) when (FalhaGeometrica(e)) { /* A interseção ainda pode resolver o par. */ }
                                if (a.Modelo == null || b.Modelo == null) { inconclusivo = true; continue; }
                                try
                                {
                                    using (var comum = BooleanOperationsUtils.ExecuteBooleanOperation(a.Modelo, b.Modelo, BooleanOperationsType.Intersect))
                                    {
                                        double volume = Math.Abs(comum.Volume);
                                        if (volume > 1e-9) return (outra, volume);
                                    }
                                }
                                catch (Exception e) when (FalhaGeometrica(e)) { inconclusivo = true; }
                            }
                        }
                        finally { foreach (var s in dois) s.Modelo?.Dispose(); }
                    }
                }
                finally { foreach (var s in um) s.Modelo?.Dispose(); }
                if (inconclusivo) throw new InvalidOperationException(mensagemInconclusiva);
                return null;
            }
        }

        internal static IEnumerable<(double Recuo, double Giro, double AvancoDn, bool InverterJoelho)> Posicoes()
        {
            // Deixar primeiro espaço de luva entre o joelho e a tomada, antes de testar outras posições na mesma reta.
            foreach (var avanco in new[] {.4, 0d, .8, 1.2, 1.6})
                foreach (var inverter in new[] {false,true}) yield return (.90,5d,avanco,inverter);
            yield return (.75,0d,0d,false);
            yield return (.50,5d,0d,false);
        }

        internal static Dictionary<NoConexaoSanitaria,List<int>> Preparar(Document doc, TopologiaConexoesSanitarias topologia,
            Pipe[] tubos, double fracaoComprimento, double giroGraus, double avancoTomadaDn, bool inverterJoelho,
            out string resumo, out Action conferirCorpos)
        {
            resumo = null;
            int maior = Enumerable.Range(0,tubos.Length).Single(i => topologia.Segmentos[i].Trecho.ReducaoExcentricaMedida);
            var transicao = topologia.Nos.Single(n => n.Tipo==TipoConexaoSanitaria.Transicao &&
                n.Portas.Any(p => p.NoInicio && p.IndiceSegmento==maior));
            int menor = transicao.Portas.Single(p => !p.NoInicio).IndiceSegmento;
            var te = topologia.Nos.Single(n => n.Ventilacao && n.Portas.Any(p => p.NoInicio && p.IndiceSegmento==menor));
            var ramoVent = te.Portas.Single(p => topologia.Segmentos[p.IndiceSegmento].Trecho.Tipo==TipoTrechoSanitario.Ventilacao);
            int meio = te.Portas.Single(p => !p.NoInicio && p.IndiceSegmento!=ramoVent.IndiceSegmento).IndiceSegmento;
            var curva = topologia.Nos.Single(n => n.Tipo==TipoConexaoSanitaria.Joelho && n.Portas.Any(p => p.NoInicio && p.IndiceSegmento==meio));
            int primeiro = curva.Portas.Single(p => !p.NoInicio).IndiceSegmento;
            if (new[] {maior,menor,meio,primeiro,ramoVent.IndiceSegmento}.Any(i => tubos[i]==null))
                throw new InvalidOperationException("Faltam os tubos para ensaiar a redução excêntrica.");
            var pequeno = topologia.Segmentos[primeiro].Trecho;
            var grande = topologia.Segmentos[maior].Trecho;
            var fonte = pequeno.InicioMm.EmPes();
            var vertice = grande.InicioMm.EmPes();
            var fimGrande = grande.FimMm.EmPes();
            var jusante = (fimGrande-vertice).Normalize();
            var horizontal = new XYZ(jusante.X,jusante.Y,0).Normalize();
            var lateral = XYZ.BasisZ.CrossProduct(horizontal);
            if ((fonte-vertice).DotProduct(lateral)<0) lateral=-lateral;
            var red = Corpo(doc,tubos[menor],tubos[maior],vertice,horizontal);
            var bolsas = ConexoesDaPrevia.PortasFisicas(red).OrderBy(b => b.Radius).ToArray();
            if (bolsas.Length!=2 || bolsas.Any(b => !DestinosDeDescarga.PortaRedonda(b)) ||
                Math.Abs(bolsas[0].Radius*2-tubos[menor].Diameter)*Medida.MmPorPe>.5 ||
                Math.Abs(bolsas[1].Radius*2-tubos[maior].Diameter)*Medida.MmPorPe>.5)
                throw new InvalidOperationException("A redução copiada não preservou as duas bolsas do catálogo.");
            int idMenor = bolsas[0].Id, idMaior = bolsas[1].Id;
            Connector Boca(int id) => PosicionarConexaoDaPrevia.Porta(red,id);
            PosicionarConexaoDaPrevia.Alinhar(doc,red,idMaior,jusante);
            var entre = Boca(idMenor).Origin-Boca(idMaior).Origin;
            var excentricidade = entre-jusante*entre.DotProduct(jusante);
            if (excentricidade.GetLength()*Medida.MmPorPe<.5) throw new InvalidOperationException("A redução disponível é concêntrica.");
            double giro = giroGraus*Math.PI/180;
            PosicionarConexaoDaPrevia.GirarAoRedorDaBoca(doc,red,idMaior,excentricidade,lateral*Math.Cos(giro)-XYZ.BasisZ*Math.Sin(giro));
            double comprimentoCorpo = -entre.DotProduct(jusante);
            if (comprimentoCorpo<=0) throw new InvalidOperationException("A orientação das bolsas da redução é incompatível com o sentido de escoamento.");
            PosicionarConexaoDaPrevia.LevarBoca(doc,red,idMaior,vertice+jusante*(fracaoComprimento*comprimentoCorpo));
            var faceMenor = Boca(idMenor).Origin;
            var faceMaior = Boca(idMaior).Origin;
            double quedaFundo = (faceMenor.Z-Boca(idMenor).Radius-faceMaior.Z+Boca(idMaior).Radius)*Medida.MmPorPe;
            if (quedaFundo < 0)
                throw new InvalidOperationException("A geratriz inferior da redução excêntrica subiria no sentido do escoamento.");
            var inicial = pequeno.FimMm.EmPes()-fonte;
            var saida = new XYZ(inicial.X,inicial.Y,0).Normalize();
            double primeiroPlano = (faceMenor-fonte).DotProduct(lateral)/saida.DotProduct(lateral);
            var k = fonte+saida*primeiroPlano;
            double reta = (faceMenor-k).DotProduct(horizontal);
            if (primeiroPlano<=0 || reta<=0) throw new InvalidOperationException("A face da redução ficaria atrás da saída da caixa.");
            double inclinacao = (fonte.Z-faceMenor.Z)/(primeiroPlano+reta);
            if (inclinacao*100<DeclividadeRamal.MinimoUsual(pequeno.DnMm))
                throw new InvalidOperationException($"A face da redução permite {inclinacao*100:0.###}% no ramal DN {pequeno.DnMm:0}.");
            k = new XYZ(k.X,k.Y,fonte.Z-primeiroPlano*inclinacao);
            var tAntigo = te.PontoMm.EmPes();
            double fracaoTomada = (tAntigo-curva.PontoMm.EmPes()).GetLength()/(vertice-curva.PontoMm.EmPes()).GetLength();
            var tomada = k+(faceMenor-k)*fracaoTomada+(faceMenor-k).Normalize()*(avancoTomadaDn*tubos[menor].Diameter);
            if ((faceMenor-tomada).DotProduct((faceMenor-k).Normalize())<=doc.Application.ShortCurveTolerance)
                throw new InvalidOperationException("A tomada ficaria além da face útil da redução.");
            // 2 DN (NBR 8160) e o máximo adotado da tabela 1 na posição real do tê, ao longo dos tubos montados: boca da caixa,
            // joelho e nó.
            var foraDaNorma = PlanejadorSanitario.ConferirTomada(pequeno.PecaId.GetValueOrDefault(),pequeno.DnMm,
                (fonte.DistanceTo(k)+k.DistanceTo(tomada))*Medida.MmPorPe);
            if (foraDaNorma!=null) throw new InvalidOperationException(foraDaNorma);
            Mover(tubos[primeiro],fonte,k);
            Mover(tubos[meio],k,tomada);
            Mover(tubos[menor],tomada,faceMenor);
            Mover(tubos[maior],faceMaior,fimGrande);
            var deltaVent = tomada-tAntigo;
            var primeiroVent = topologia.Segmentos[ramoVent.IndiceSegmento].Trecho;
            var eixoDaCaixa = (faceMenor-k).Normalize();
            var eixoVent = primeiroVent.FimMm.EmPes()-primeiroVent.InicioMm.EmPes();
            // A boca lateral de uma tomada de 90° também gira quando a passagem recebe a declividade real.
            var ajusteDaBoca = -eixoDaCaixa*eixoVent.DotProduct(eixoDaCaixa);
            AjustarVentilacao(topologia,tubos,ramoVent.IndiceSegmento,tomada,primeiroVent.FimMm.EmPes()+deltaVent+ajusteDaBoca);
            doc.Regenerate();
            Ligar(ConexoesDaPrevia.Ponta(tubos[menor],faceMenor),Boca(idMenor));
            Ligar(ConexoesDaPrevia.Ponta(tubos[maior],faceMaior),Boca(idMaior));
            FamilyInstance cotovelo;
            var montante = ConexoesDaPrevia.Ponta(tubos[primeiro],k);
            var jusanteDoJoelho = ConexoesDaPrevia.Ponta(tubos[meio],k);
            try { cotovelo = inverterJoelho ? doc.Create.NewElbowFitting(jusanteDoJoelho,montante) : doc.Create.NewElbowFitting(montante,jusanteDoJoelho); }
            catch (Autodesk.Revit.Exceptions.ApplicationException e) { throw new InvalidOperationException("Joelho da caixa na posição ajustada. "+e.Message,e); }
            doc.Regenerate();
            if (inverterJoelho) InverterLuva(doc,cotovelo);
            var idsTomada = new[] {meio,menor,ramoVent.IndiceSegmento};
            void ConferirConjunto(List<int> ids)
            {
                var familiasTomada = ids.Select(id => (FamilyInstance)doc.GetElement(new ElementId(id))).ToArray();
                ConferirCorpos(red,familiasTomada.Concat(new[]{cotovelo}));
                ConferirCorpos(cotovelo,familiasTomada);
                for (int i=1;i<familiasTomada.Length;i++) ConferirCorpos(familiasTomada[i],familiasTomada.Take(i));
                if (pequeno.PecaId.HasValue && doc.GetElement(new ElementId(pequeno.PecaId.Value)) is FamilyInstance caixa)
                    ConferirCorpos(caixa,familiasTomada.Concat(new[]{cotovelo}));
            }
            var tomadaIds = Tomada(doc,idsTomada.Select(i => tubos[i]).ToArray(),tomada,
                idsTomada.Select(i => topologia.Segmentos[i].Trecho).ToArray(),ConferirConjunto);
            conferirCorpos = () => ConferirConjunto(tomadaIds);
            var montados = new Dictionary<NoConexaoSanitaria,List<int>>();
            montados[te] = tomadaIds;
            foreach (var par in new[] {(transicao,red),(curva,cotovelo)})
            {
                var adjacentes = par.Item1.Portas.Select(p => tubos[p.IndiceSegmento]).ToArray();
                montados[par.Item1] = ConexoesDaPrevia.ConferirLigacoes(par.Item2,adjacentes);
                foreach (var porta in par.Item1.Portas)
                    ConexoesDaPrevia.ConferirDeclividade(tubos[porta.IndiceSegmento],topologia.Segmentos[porta.IndiceSegmento]);
            }
            foreach (var porta in te.Portas)
                ConexoesDaPrevia.ConferirDeclividade(tubos[porta.IndiceSegmento],topologia.Segmentos[porta.IndiceSegmento]);
            resumo = $"Redução excêntrica DN {pequeno.DnMm:0}/{grande.DnMm:0}. A geratriz inferior desce {quedaFundo:0.###} mm. Os corpos e subcomponentes da redução, da tomada e do joelho da caixa foram conferidos.";
            return montados;
        }
    }
}
