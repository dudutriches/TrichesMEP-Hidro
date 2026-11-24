# Vigas no Revit 2023

Abra uma cópia de QA com um joelho ligado a um tubo de pelo menos 305 mm. As duas peças devem estar fora de grupos. Use o título do documento ativo em `-Documento`. A pasta de QA deve ser uma pasta de execução aceita pela ponte do Revit.

```powershell
.\rodar.ps1 -Documento $tituloDaCopia -PastaBuild $build -Ponte $ponte -PastaQa $fila -Evidencia $json
```

A bancada copia o par físico, registra as pendências dos vínculos presentes e verifica como a prévia informa uma montagem incompleta. Insere um sólido retangular de categoria estrutural sobre o par, mede a folga de 7 mm e repete com 507 mm para verificar o limite de leitura de 300 mm. Em seguida, cria um RVT de controle, vincula-o com giro de 90 graus e translação sobre o tubo, e afasta o vínculo lateralmente por 3 m.

O grupo de transações reverte os elementos temporários. O recibo verifica o inventário, a seleção, a vista e o estado de modificação. A pasta individual de execução contém o RVT sintético, o manifesto de binários e a sonda compilada. O recibo contém identificadores e nomes do modelo de QA e deve ser mantido junto das evidências locais.
