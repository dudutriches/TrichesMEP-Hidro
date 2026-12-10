using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

public static partial class TaskCommand
{
    sealed class ConfiguracaoPares
    {
        public int[] pares { get; set; }
        public double[] comprimentosComInterferencia { get; set; }
        public string fonte { get; set; }
    }

    sealed class TiposDaCopia : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args)
        {
            return DuplicateTypeAction.UseDestinationTypes;
        }
    }

    static string TestarSelecao(UIApplication app, Document copia, string root)
    {
        var json = new JavaScriptSerializer();
        var cfg = json.Deserialize<ConfiguracaoPares>(File.ReadAllText(Path.Combine(root, "pares.json")));
        var original = app.Application.Documents.Cast<Document>().SingleOrDefault(d =>
            string.Equals(d.PathName, cfg.fonte, StringComparison.OrdinalIgnoreCase));
        if (original == null || original.Equals(copia))
            throw new InvalidOperationException("A fonte aberta deve ser o modelo usado para a cópia isolada.");
        var tubos = cfg.pares.Select(id => (Pipe)original.GetElement(new ElementId(id))).ToArray();
        if (tubos.Any(p => p == null)) throw new InvalidOperationException("Um dos tubos não existe na fonte aberta.");
        var resultado = new Dictionary<string, object>();
        var testes = new List<Dictionary<string, object>>();
        var antes = Elementos(copia);
        var estadoFonte = Extremidades(tubos);
        var modificado = original.IsModified;
        MethodInfo aplicar = null;
        Assembly core = null;
        ResolveEventHandler resolver = (s,e) => core != null && e.Name == core.FullName ? core : null;
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try
        {
            if (File.Exists(Path.Combine(root, "TrichesMEP.Hidro.dll")))
            {
                core = Assembly.Load(File.ReadAllBytes(Path.Combine(root, "TrichesMEP.Hidro.Core.dll")));
                var produto = Assembly.Load(File.ReadAllBytes(Path.Combine(root, "TrichesMEP.Hidro.dll")));
                resultado["mvid"] = produto.ManifestModule.ModuleVersionId.ToString();
                var fluxo = produto.GetType("TrichesMEP.Hidro.Revit.FerramentasMep.FluxoInspecao", true);
                aplicar = fluxo.GetMethod("AplicarSelecao", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                    null, new[] { typeof(Pipe), typeof(XYZ), typeof(Pipe), typeof(XYZ), typeof(Func<double,bool,double>) }, null);
                if (aplicar == null) throw new MissingMethodException(fluxo.FullName, "AplicarSelecao");
            }
            foreach (var coluna in new[] { tubos[0], tubos[2] })
            foreach (var coletor in new[] { tubos[1], tubos[3] })
            foreach (var invertida in new[] { false, true })
                testes.Add(TestarPar(copia,coluna,coletor,Sistema(coluna).Id != Sistema(coletor).Id,invertida,aplicar));
            if (tubos.Length == 6)
            {
                try { ConferirReferencia(copia,tubos[4],tubos[5],cfg,aplicar,resultado,testes); }
                catch (InvalidOperationException ex) {
                    testes.Add(new Dictionary<string,object> {
                        { "aprovado", false }, { "caso", "referência manual" }, { "falha", ex.Message }
                    });
                }
            }
            if (aplicar != null)
            {
                var tipo = (PipeType)copia.GetElement(tubos[0].GetTypeId());
                var sistema = (PipingSystemType)copia.GetElement(Sistema(tubos[0]).Id);
                var nivel = (Level)copia.GetElement(tubos[0].ReferenceLevel.Id);
                foreach (var invertida in new[] { false, true })
                foreach (var extremosInvertidos in new[] { false, true })
                {
                    int substituicoes = 0;
                    bool ladoCorreto = false;
                    var caso = Caso(copia, null, "joelho existente", tipo, sistema, nivel, (coluna, coletor, pe, a) => {
                        var comum = EntradaComJoelho(coluna,coletor);
                        var entrada = EntradaColetor(coluna,coletor);
                        var outra = OutraPonta(coletor,entrada);
                        ladoCorreto = comum != null && comum.Origin.DistanceTo(entrada)*Mm < 0.1 &&
                            entrada.DistanceTo(pe) < outra.DistanceTo(pe);
                        Func<double,bool,double> escolher = (minimo,substituir) => {
                            if (substituir) ++substituicoes;
                            return a;
                        };
                        var args = invertida ? new object[] { coletor,entrada,coluna,pe,escolher } : new object[] { coluna,pe,coletor,entrada,escolher };
                        aplicar.Invoke(null,args);
                    }, extremosInvertidos);
                    caso["extremosColetorInvertidos"] = extremosInvertidos;
                    caso["ladoDoJoelhoIdentificado"] = ladoCorreto;
                    caso["caso"] = "coletor nivelado com joelho existente";
                    caso["primeiro"] = invertida ? "coletor" : "coluna";
                    caso["substituicaoIdentificada"] = substituicoes == 1;
                    caso["aprovado"] = (bool)caso["aprovado"] && substituicoes == 1 && ladoCorreto;
                    testes.Add(caso);
                }
            }
        }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
        bool intacto = estadoFonte.SequenceEqual(Extremidades(tubos)) && original.IsModified == modificado;
        bool restaurado = antes.SetEquals(Elementos(copia));
        resultado["ensaiado"] = aplicar != null;
        resultado["casos"] = testes;
        resultado["fontePreservada"] = intacto;
        resultado["copiaRestaurada"] = restaurado;
        resultado["aprovado"] = intacto && restaurado && testes.All(c => (bool)c["aprovado"]);
        return json.Serialize(resultado);
    }

    static void ConferirReferencia(Document copia, Pipe coluna, Pipe coletor, ConfiguracaoPares cfg, MethodInfo aplicar,
        Dictionary<string,object> resultado, List<Dictionary<string,object>> testes)
    {
        // Uma referência manual deve ter o caminho físico coluna -> joelho -> junção -> coletor,
        // além da saída da junção ligada ao tampão por um tubo. Um joelho simples não mede essas bocas.
        const string motivo = "O par de referência precisa conectar a coluna ao coletor por joelho, junção e acesso com tampão.";
        var joelho = Ligados(Portas(coluna).OrderBy(p => p.Origin.Z).First()).OfType<FamilyInstance>().SingleOrDefault();
        var mecanico = joelho == null ? null : joelho.MEPModel as MechanicalFitting;
        if (mecanico == null || mecanico.PartType != PartType.Elbow) throw new InvalidOperationException(motivo);
        var juncao = JuncaoDoColetor(joelho,coletor);
        if (juncao == null) throw new InvalidOperationException(motivo);
        var acesso = Vizinhos(juncao).OfType<Pipe>().SingleOrDefault(p => p.Id != coletor.Id);
        if (acesso == null || !Vizinhos(acesso).OfType<FamilyInstance>().Any(f => {
            var m = f.MEPModel as MechanicalFitting;
            return m != null && (m.PartType == PartType.Cap || m.PartType == PartType.EndCap);
        })) throw new InvalidOperationException(motivo);
        var entrada = Portas(coletor).Single(p => Liga(p,juncao)).Origin;
        var alturas = BocasMontagem(coluna,coletor,OutraPonta(coletor,entrada));
        double aMedido = ((LocationCurve)acesso.Location).Curve.Length * Mm;
        resultado["AObservadoAposAjusteManualMm"] = aMedido;
        foreach (double comprimento in new[]{2.6,50.0,150.0,200.0,aMedido}.Distinct())
            testes.Add(TestarPar(copia,coluna,coletor,false,false,aplicar,comprimento,alturas,
                (cfg.comprimentosComInterferencia ?? new double[0]).Contains(comprimento)));
        if (aplicar != null)
        {
            // Uma única boca deliberadamente afastada precisa reprovar uma montagem que passa nas demais medidas.
            var deslocado = (XYZ[])alturas.Clone();
            deslocado[1] += XYZ.BasisX * (2 / Mm);
            var controle = TestarPar(copia,coluna,coletor,false,false,aplicar,aMedido,deslocado);
            bool reprovouPelaReferencia = controle.ContainsKey("posicoesManuaisAte05Mm") &&
                !(bool)controle["posicoesManuaisAte05Mm"] && !(bool)controle["aprovado"] &&
                (bool)controle["montagemValida"] && (bool)controle["sistemasPreservados"] &&
                (bool)controle["extremosEVizinhosPreservados"];
            resultado["controleBocaDeslocada"] = controle;
            if (!reprovouPelaReferencia) throw new InvalidOperationException("A sonda não detectou a boca de referência deslocada.");
        }
    }

    static Dictionary<string, object> TestarPar(Document copia, Pipe colunaFonte, Pipe coletorFonte,
        bool misto, bool invertida, MethodInfo aplicar, double comprimentoMm = 200, XYZ[] alvoManual = null, bool colisaoEsperada = false)
    {
        var r = new Dictionary<string, object> {{"aprovado",false},{"misto",misto},{"primeiro",invertida?"coletor":"coluna"},{"ASolicitadoNaQaMm",comprimentoMm}};
        using (var g = new TransactionGroup(copia, "QA inspeção nas duas ordens"))
        {
            g.Start();
            try
            {
                Pipe coluna, coletor;
                var deslocamento = XYZ.Zero;
                var cDisco = copia.GetElement(colunaFonte.Id) as Pipe;
                var hDisco = copia.GetElement(coletorFonte.Id) as Pipe;
                var entradaFonte = EntradaColetor(colunaFonte,coletorFonte);
                var saidaFonte = OutraPonta(coletorFonte,entradaFonte);
                bool mesmosExtremos = cDisco != null && hDisco != null && cDisco.UniqueId == colunaFonte.UniqueId &&
                    hDisco.UniqueId == coletorFonte.UniqueId && Extremo(cDisco,true).DistanceTo(Extremo(colunaFonte,true))*Mm < 0.1 &&
                    Portas(hDisco).Any(p => p.Origin.DistanceTo(saidaFonte)*Mm < 0.1);
                bool joelhoGravado = mesmosExtremos && EntradaComJoelho(cDisco,hDisco) != null;
                if (!misto && (joelhoGravado || (IgualAoVivo(colunaFonte,cDisco) && IgualAoVivo(coletorFonte,hDisco) &&
                    VizinhosNaPonta(cDisco,Extremo(cDisco,false)).Length == 0 && VizinhosNaPonta(hDisco,entradaFonte).Length == 0)))
                {
                    coluna = cDisco;
                    coletor = hDisco;
                    r["origem"] = joelhoGravado ? "tubos com joelho existente na cópia do RVT" : "tubos livres da cópia do RVT";
                }
                else
                {
                    var mover = XYZ.BasisX * 120;
                    var moverColuna = mover;
                    if (misto)
                    {
                        var pe = Extremo(colunaFonte,false);
                        var livre = entradaFonte;
                        var eixo = livre - saidaFonte;
                        var normal = new XYZ(-eixo.Y,eixo.X,0).Normalize();
                        moverColuna += normal * (livre-pe).DotProduct(normal);
                    }
                    using (var t = new Transaction(copia,"Copiar tubos e vizinhos da sessão"))
                    {
                        t.Start();
                        coluna = CopiarTubo(copia, colunaFonte, moverColuna, Extremo(colunaFonte,true));
                        coletor = CopiarTubo(copia, coletorFonte, mover, saidaFonte);
                        if (t.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Falha ao copiar os tubos.");
                    }
                    r["origem"] = misto ? "cópia das duas redes em plano comum" : "cópia dos tubos e vizinhos da sessão, transladados juntos";
                    deslocamento = mover;
                }
                var peColuna = Extremo(coluna,false);
                var extremoColetor = saidaFonte + deslocamento;
                var pontaLivre = OutraPonta(coletor, extremoColetor);
                var extremoColuna = Extremo(coluna,true);
                var colAntes = VizinhosNaPonta(coluna,extremoColuna);
                var colHAntes = VizinhosNaPonta(coletor,extremoColetor);
                if (colAntes.Length == 0 || colHAntes.Length == 0 || (EntradaComJoelho(coluna,coletor) == null &&
                    (VizinhosNaPonta(coluna,peColuna).Length != 0 || VizinhosNaPonta(coletor,pontaLivre).Length != 0)))
                    throw new InvalidOperationException("A cópia não conservou as pontas livres e os vizinhos externos da fonte.");
                var cSistema = Sistema(coluna); var hSistema = Sistema(coletor);
                r["sistemaColunaAntes"] = cSistema.Name;
                r["sistemaColetorAntes"] = hSistema.Name;
                r["afastamentoTransversalMm"] = DistanciaProjetada(coluna,coletor);
                if (aplicar == null) { r["aprovado"] = true; return r; }
                var idC = coluna.Id; var idH = coletor.Id;
                int pedidos = 0;
                Func<double,bool,double> comprimento = (minimo,substituir) => { ++pedidos; return comprimentoMm; };
                var args = invertida ? new object[]{coletor,pontaLivre,coluna,peColuna,comprimento}
                    : new object[]{coluna,peColuna,coletor,pontaLivre,comprimento};
                var antes = Elementos(copia);
                var pontosAntes = Extremidades(coluna,coletor);
                var idsTipo = new[]{coluna.GetTypeId(),coletor.GetTypeId()}.Distinct().ToArray();
                var regrasAntes = idsTipo.SelectMany(id => RegrasDoTipo((PipeType)copia.GetElement(id))).ToArray();
                try { aplicar.Invoke(null,args); }
                catch (TargetInvocationException ex)
                {
                    var erro = ex.InnerException ?? ex;
                    r["recusa"] = erro.Message;
                    coluna = (Pipe)copia.GetElement(idC); coletor = (Pipe)copia.GetElement(idH);
                    bool intacto = antes.SetEquals(Elementos(copia)) && pontosAntes.SequenceEqual(Extremidades(coluna,coletor)) &&
                        Sistema(coluna).Id == cSistema.Id && Sistema(coletor).Id == hSistema.Id &&
                        regrasAntes.SequenceEqual(idsTipo.SelectMany(id => RegrasDoTipo((PipeType)copia.GetElement(id))));
                    r["intactoNaRecusa"] = intacto;
                    r["interferenciaEsperada"] = colisaoEsperada;
                    r["aprovado"] = colisaoEsperada && intacto && erro is InvalidOperationException &&
                        erro.Message.IndexOf("tampão",StringComparison.OrdinalIgnoreCase)>=0 &&
                        erro.Message.IndexOf("junção",StringComparison.OrdinalIgnoreCase)>=0;
                    return r;
                }
                coluna = (Pipe)copia.GetElement(idC); coletor = (Pipe)copia.GetElement(idH);
                r["sistemaColunaDepois"] = Sistema(coluna).Name;
                r["sistemaColetorDepois"] = Sistema(coletor).Name;
                bool vizinhos = colAntes.SequenceEqual(VizinhosNaPonta(coluna,extremoColuna)) &&
                    colHAntes.SequenceEqual(VizinhosNaPonta(coletor,extremoColetor));
                r["extremosEVizinhosPreservados"] = vizinhos;
                bool montagem = Medir(r,coluna,coletor,extremoColuna,extremoColetor,pontaLivre,comprimentoMm,false);
                r["montagemValida"] = montagem;
                var originais = new[] { cSistema.Id, hSistema.Id };
                var sistemaFinalColetor = Sistema(coletor).Id;
                bool sistemasPreservados = originais.Contains(Sistema(coluna).Id) && originais.Contains(sistemaFinalColetor) &&
                    (int)r["idSistemaInspecao"] == sistemaFinalColetor.IntegerValue;
                r["sistemasPreservados"] = sistemasPreservados;
                bool posicoesConferem = true;
                if (alvoManual != null)
                {
                    var pontos = BocasMontagem(coluna,coletor,extremoColetor);
                    var desvios = pontos.Select((p,i)=>(p-deslocamento).DistanceTo(alvoManual[i])*Mm).ToArray();
                    r["deltaBocaJoelhoColunaMm"] = desvios[0]; r["deltaBocaJoelhoJuncaoMm"] = desvios[1];
                    r["deltaBocaJuncaoColetorMm"] = desvios[2];
                    posicoesConferem = desvios.All(d => d <= 0.5);
                    r["posicoesManuaisAte05Mm"] = posicoesConferem;
                }
                r["aprovado"] = !colisaoEsperada && pedidos == 1 && vizinhos && montagem && sistemasPreservados && posicoesConferem;
            }
            catch (Exception e) { r["falha"] = e.Message; }
            finally { g.RollBack(); }
        }
        return r;
    }

    static double DistanciaProjetada(Pipe coluna, Pipe coletor)
    {
        var a = Extremo(coletor,false); var b = Extremo(coletor,true); var pe = Extremo(coluna,false);
        var rumo = new XYZ(b.X-a.X,b.Y-a.Y,0).Normalize();
        return Math.Abs((pe-a).DotProduct(new XYZ(-rumo.Y,rumo.X,0)))*Mm;
    }

    static XYZ[] BocasMontagem(Pipe coluna, Pipe coletor, XYZ saida)
    {
        var joelho = VizinhoOposto(coluna,Extremo(coluna,true));
        var juncao = VizinhoOposto(coletor,saida);
        return new[] { Portas(joelho).Single(p=>Liga(p,coluna)).Origin,Portas(joelho).Single(p=>!Liga(p,coluna)).Origin,
            Portas(juncao).Single(p=>Liga(p,coletor)).Origin };
    }

    static Connector EntradaComJoelho(Pipe coluna, Pipe coletor)
    {
        var pe = Portas(coluna).OrderBy(p=>p.Origin.Z).First();
        var joelho = Ligados(pe).OfType<FamilyInstance>().SingleOrDefault();
        if (joelho == null || ((MechanicalFitting)joelho.MEPModel).PartType != PartType.Elbow) return null;
        return Portas(coletor).SingleOrDefault(p => Liga(p,joelho));
    }

    static XYZ EntradaColetor(Pipe coluna, Pipe coletor)
    {
        var comum = EntradaComJoelho(coluna,coletor);
        if (comum != null) return comum.Origin;
        var portas = Portas(coletor);
        var livres = portas.Where(p => !p.IsConnected).ToArray();
        if (livres.Length == 1) return livres[0].Origin;

        // Na montagem manual ambas as pontas podem estar ocupadas. Siga o joelho até a junção de referência.
        var pe = Extremo(coluna,false);
        var joelho = Ligados(Portas(coluna).OrderBy(p=>p.Origin.Z).First()).OfType<FamilyInstance>().SingleOrDefault();
        if (joelho != null)
        {
            var juncao = JuncaoDoColetor(joelho,coletor);
            if (juncao != null) return portas.Single(p=>Liga(p,juncao)).Origin;
        }
        // Para tubos sem ligação identificável, o clique simulado fica na extremidade de montante;
        // em coletores nivelados usa a ponta mais próxima ao pé da coluna.
        return Math.Abs(portas[0].Origin.Z-portas[1].Origin.Z)*Mm < 0.001
            ? portas.OrderBy(p=>p.Origin.DistanceTo(pe)).First().Origin
            : portas.OrderByDescending(p=>p.Origin.Z).First().Origin;
    }

    static FamilyInstance JuncaoDoColetor(FamilyInstance joelho, Pipe coletor)
    {
        var vizinhos = Vizinhos(joelho).OfType<FamilyInstance>().ToArray();
        var ligados = vizinhos.Concat(vizinhos.Where(f => ((MechanicalFitting)f.MEPModel).PartType == PartType.Transition)
            .SelectMany(Vizinhos).OfType<FamilyInstance>());
        return ligados.SingleOrDefault(f => Portas(f).Length == 3 && Vizinhos(f).Any(e => e.Id == coletor.Id));
    }

    static XYZ OutraPonta(Pipe tubo, XYZ conhecida)
    {
        return Portas(tubo).Single(p => p.Origin.DistanceTo(conhecida)*Mm > 0.2).Origin;
    }

    static bool IgualAoVivo(Pipe vivo, Pipe gravado)
    {
        return gravado != null && vivo.UniqueId == gravado.UniqueId && ExtremosIguais(vivo,gravado,XYZ.Zero) &&
            Extremidades(vivo).SequenceEqual(Extremidades(gravado)) && Sistema(vivo).Id == Sistema(gravado).Id;
    }

    static XYZ Extremo(Pipe p,bool alto)
    {
        var ordenados = Portas(p).OrderBy(c=>c.Origin.Z);
        return (alto ? ordenados.Last() : ordenados.First()).Origin;
    }

    static string[] VizinhosNaPonta(Pipe p, XYZ ponta)
    {
        var c = Portas(p).Single(v => v.Origin.DistanceTo(ponta) * Mm < 0.2);
        return c.AllRefs.Cast<Connector>().Where(o => o.Owner.Id != p.Id && o.ConnectorType == ConnectorType.End && c.IsConnectedTo(o))
            .Select(o => o.Owner.Id.IntegerValue + "/" + o.Id).OrderBy(s=>s).ToArray();
    }

    static Pipe CopiarTubo(Document copia, Pipe fonte, XYZ mover, XYZ pontaPreservada)
    {
        var protegida = Portas(fonte).Single(p=>p.Origin.DistanceTo(pontaPreservada)*Mm < 0.2);
        var ids = new[] {fonte.Id}.Concat(Ligados(protegida).Select(e=>e.Id)).Distinct().ToArray();
        using (var op = new CopyPasteOptions())
        {
            op.SetDuplicateTypeNamesHandler(new TiposDaCopia());
            var novos = ElementTransformUtils.CopyElements(fonte.Document,ids,copia,Transform.CreateTranslation(mover),op);
            copia.Regenerate();
            return novos.Select(copia.GetElement).OfType<Pipe>().Single(p => ExtremosIguais(fonte,p,mover));
        }
    }

    static bool ExtremosIguais(Pipe fonte,Pipe copia,XYZ mover)
    {
        var portasCopia = Portas(copia);
        return Portas(fonte).All(p => portasCopia.Any(c => (p.Origin+mover).DistanceTo(c.Origin)*Mm < 0.2));
    }
}
