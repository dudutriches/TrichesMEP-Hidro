using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit
{
    internal sealed class ErrosMontagem : IFailuresPreprocessor
    {
        internal string Mensagem { get; private set; }
        internal ElementId PlanoDeColocacao { get; set; }

        internal void Configurar(Transaction tx)
        {
            using (var opcoes = tx.GetFailureHandlingOptions())
                tx.SetFailureHandlingOptions(opcoes.SetClearAfterRollback(true)
                    .SetFailuresPreprocessor(this).SetForcedModalHandling(true));
        }

        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            if (PlanoDeColocacao != null)
            {
                // A porta inclinada pode exigir precisamente esse plano próximo de um eixo do projeto.
                foreach (var aviso in accessor.GetFailureMessages())
                {
                    if (aviso.GetSeverity() != FailureSeverity.Warning ||
                        !aviso.GetFailureDefinitionId().Equals(BuiltInFailures.InaccurateFailures.InaccurateRefPlane)) continue;
                    var ids = aviso.GetFailingElementIds();
                    if (ids.Count == 1 && ids.Contains(PlanoDeColocacao)) accessor.DeleteWarning(aviso);
                }
            }
            var erro = accessor.GetFailureMessages().FirstOrDefault(f => f.GetSeverity() != FailureSeverity.Warning);
            if (erro == null) return FailureProcessingResult.Continue;
            Mensagem = erro.GetDescriptionText();
            return FailureProcessingResult.ProceedWithRollBack;
        }
    }
}
