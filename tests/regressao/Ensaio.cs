using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

// Layouts: roda o planejador em cada caso e variante (ordem e ids das peças) e grava uma linha JSON por execução.
// Uso: Ensaio.exe <casos.json> <primeiro caso> <caso depois do último>
// O campo "ms" é o tempo do planejador e fica fora da comparação. A ordem dos campos faz parte da saída.
public class Boca {public double[] p{get;set;} public double[] d{get;set;}}
public class Item:Boca {public string tipo{get;set;} public double dn{get;set;} public Boca[] entradas{get;set;}}
public class Variante {public string nome{get;set;} public int[] ordem{get;set;} public int[] ids{get;set;}}
public class Caso {public int caso{get;set;} public string tipo{get;set;} public Item[] pecas{get;set;} public Variante[] variantes{get;set;}}
class Ensaio {
 static Ponto P(double[] a){return new Ponto(a[0],a[1],a[2]);}
 static Ponto? E(double[] a){return a==null?(Ponto?)null:P(a);}
 static double D(Ponto a,Ponto b){return Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2)+Math.Pow(a.Z-b.Z,2));}
 static string Ref(Ponto p){return string.Format(CultureInfo.InvariantCulture,"{0:F3},{1:F3},{2:F3}",Math.Round(p.X,3),Math.Round(p.Y,3),Math.Round(p.Z,3));}
 static string Sig(IEnumerable<string> xs){using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",xs.OrderBy(x=>x,StringComparer.Ordinal))))).Replace("-","").Substring(0,20);}
 static PecaSanitaria Inst(Item i,int id){
  var p=new PecaSanitaria(id,(TipoPecaSanitaria)Enum.Parse(typeof(TipoPecaSanitaria),i.tipo),P(i.p),i.dn){DirecaoSaida=E(i.d)};
  if(p.Tipo==TipoPecaSanitaria.CaixaSifonada){p.GiroDeCaixaBloqueado=true;p.DiametroCorpoMm=200;p.FechoHidricoMm=50;p.Entradas=i.entradas.Select(a=>new EntradaCaixaSanitaria(P(a.p),40){Direcao=E(a.d)}).ToArray();}
  return p;
 }
 static object Rodar(Caso c,Variante v){
  var pecas=v.ordem.Select(i=>Inst(c.pecas[i],v.ids[i])).ToArray();
  var sw=Stopwatch.StartNew();
  IReadOnlyList<AlternativaSanitaria> ops;
  try {ops=PlanejadorSanitario.Gerar(pecas);}
  catch(ArgumentException e){sw.Stop();return new {caso=c.caso,tipo=c.tipo,n=pecas.Length,variante=v.nome,ok=false,ms=sw.Elapsed.TotalMilliseconds,erro=e.Message};}
  sw.Stop();var saidas=pecas.Where(p=>p.Tipo!=TipoPecaSanitaria.RaloSeco).ToArray();var metrics=ops.Select(a=>{
   var r=new RetratoAlternativaSanitaria(a,saidas);var grav=r.Trechos.Where(s=>s.Trecho.Tipo==TipoTrechoSanitario.Esgoto).Select(s=>s.Trecho).ToArray();
   int j=r.Nos.Count(b=>b.Tipo==TipoConexaoSanitaria.Joelho && b.Portas.Any(x=>grav.Contains(r.Segmentos[x.IndiceSegmento].Trecho)));
   var hash=Sig(r.Trechos.Select(s=>s.Trecho.Tipo+"/"+(s.PecaDona.HasValue?Array.IndexOf(v.ids,s.PecaDona.Value):-1)+"/"+s.Trecho.DnMm+"/"+Ref(s.Trecho.InicioMm)+"/"+Ref(s.Trecho.FimMm)));
   var custos=new double[]{r.Desvios,r.CurvasCaixa,r.CurvasTotais,r.ComprimentoMm};
   return new {nome=a.Nome,id=hash,joelhos=j,mm=grav.Sum(s=>D(s.InicioMm,s.FimMm)),pts=r.PendenciasDaTopologia.Count,custos=custos,
    pendenciasDaTopologia=r.PendenciasDaTopologia.ToArray(),pendenciasDaAlternativa=r.PendenciasDaAlternativa.ToArray()};}).ToArray();
  var melhor=metrics.OrderBy(m=>m.joelhos).ThenBy(m=>m.mm).First();
  return new {caso=c.caso,tipo=c.tipo,n=pecas.Length,variante=v.nome,ok=true,ms=sw.Elapsed.TotalMilliseconds,quant=ops.Count,assinatura=Sig(metrics.Select(a=>a.id)),primeira=metrics[0].id,joelhos=melhor.joelhos,mm=melhor.mm,opcoes=metrics};
 }
 public static void Main(string[] args){CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;Console.OutputEncoding=new UTF8Encoding(false);var js=new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
  var casos=js.Deserialize<Caso[]>(File.ReadAllText(args[0],Encoding.UTF8));int a=int.Parse(args[1]),b=int.Parse(args[2]);Rodar(casos[0],casos[0].variantes[0]);
  for(int i=a;i<b;i++) foreach(var v in casos[i].variantes)Console.WriteLine(js.Serialize(Rodar(casos[i],v)));
 }
}
