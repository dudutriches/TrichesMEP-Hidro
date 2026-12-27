using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class LoteDaPrevia
    {
        // O máximo: com a planta muito afastada, os traços do passo mínimo passariam do limite de índices de 16 bits do buffer, e
        // as linhas seguintes sairiam erradas.
        private const int TracosPorTrecho = 400;
        private const double ParteCheiaDoTraco = 0.6;

        /// <summary>Os traços de um trecho tracejado: o DirectContext3D não tem tracejado, e cada traço é um segmento.</summary>
        internal static IEnumerable<(XYZ De, XYZ Ate)> Tracejar(XYZ de, XYZ ate, double passoMinimoPes)
        {
            XYZ delta = ate - de;
            double comprimento = delta.GetLength(), passo = Math.Max(passoMinimoPes, comprimento / TracosPorTrecho);
            for (double inicio = 0; inicio < comprimento; inicio += passo)
                yield return (de + delta * (inicio / comprimento),
                    de + delta * (Math.Min(inicio + passo * ParteCheiaDoTraco, comprimento) / comprimento));
        }

        internal static void EnviarVertices(Transform transformacao, bool faces, int quantidade,
            Action<VertexStreamPositionColored> preencher)
        {
            var tipo = faces ? PrimitiveType.TriangleList : PrimitiveType.LineList;
            int largura = faces ? 3 : 2;
            Enviar(transformacao, tipo, quantidade, quantidade / largura, preencher, buffer =>
            {
                if (faces)
                {
                    using (var indices = buffer.GetIndexStreamTriangle())
                        for (int i = 0; i < quantidade; i += 3) indices.AddTriangle(new IndexTriangle(i, i + 1, i + 2));
                }
                else
                {
                    using (var indices = buffer.GetIndexStreamLine())
                        for (int i = 0; i < quantidade; i += 2) indices.AddLine(new IndexLine(i, i + 1));
                }
            });
        }

        internal static void EnviarFaixas(Transform transformacao, XYZ[][] contornos, ColorWithTransparency cor)
        {
            Enviar(transformacao, PrimitiveType.TriangleList, contornos.Sum(p => p.Length),
                contornos.Sum(p => p.Length - 2),
                vertices =>
                {
                    foreach (var contorno in contornos)
                        foreach (XYZ ponto in contorno)
                            vertices.AddVertex(new VertexPositionColored(ponto, cor));
                },
                buffer =>
                {
                    using (var indices = buffer.GetIndexStreamTriangle())
                    {
                        int primeiro = 0;
                        foreach (var contorno in contornos)
                        {
                            for (int i = primeiro; i + 3 < primeiro + contorno.Length; i += 2)
                            {
                                // Sentido anti-horário visto de cima: a face fica voltada para quem olha a planta.
                                indices.AddTriangle(new IndexTriangle(i, i + 1, i + 2));
                                indices.AddTriangle(new IndexTriangle(i + 1, i + 3, i + 2));
                            }
                            primeiro += contorno.Length;
                        }
                    }
                });
        }

        private static void Enviar(Transform transformacao, PrimitiveType tipo, int vertices, int primitivas,
            Action<VertexStreamPositionColored> preencherVertices, Action<IndexBuffer> preencherIndices)
        {
            const VertexFormatBits atributos = VertexFormatBits.PositionColored;
            int tamanhoVertices = vertices * VertexPositionColored.GetSizeInFloats();
            int tamanhoIndices = primitivas * (tipo == PrimitiveType.LineList
                ? IndexLine.GetSizeInShortInts() : IndexTriangle.GetSizeInShortInts());
            using (var bufferVertices = new VertexBuffer(tamanhoVertices))
            using (var bufferIndices = new IndexBuffer(tamanhoIndices))
            using (var formato = new VertexFormat(atributos))
            using (var efeito = new EffectInstance(atributos))
            {
                bufferVertices.Map(tamanhoVertices);
                try
                {
                    using (var fluxo = bufferVertices.GetVertexStreamPositionColored()) preencherVertices(fluxo);
                }
                finally { bufferVertices.Unmap(); }

                bufferIndices.Map(tamanhoIndices);
                try { preencherIndices(bufferIndices); }
                finally { bufferIndices.Unmap(); }

                DrawContext.SetWorldTransform(transformacao);
                try
                {
                    DrawContext.FlushBuffer(bufferVertices, vertices, bufferIndices, tamanhoIndices, formato, efeito, tipo, 0, primitivas);
                }
                // Desfeita depois do envio: senão a transformação do quadro valeria para o resto da cena.
                finally { DrawContext.SetWorldTransform(Transform.Identity); }
            }
        }
    }
}
