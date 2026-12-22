using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit
{
    internal sealed class ErrosMontagem : IFailuresPreprocessor
    {
        private readonly bool _dialogoDoRevit;

        internal ErrosMontagem(bool dialogoDoRevit = false)
        {
            _dialogoDoRevit = dialogoDoRevit;
        }

        internal string Mensagem { get; private set; }
        internal ElementId PlanoDeColocacao { get; set; }

        internal void Configurar(Transaction tx)
        {
            using (var opcoes = tx.GetFailureHandlingOptions())
            {
                var configuradas = opcoes.SetClearAfterRollback(true).SetForcedModalHandling(true);
                // Sem preprocessador, o erro segue sem resolução automática para o diálogo modal do Revit.
                tx.SetFailureHandlingOptions(_dialogoDoRevit ? configuradas : configuradas.SetFailuresPreprocessor(this));
            }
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
