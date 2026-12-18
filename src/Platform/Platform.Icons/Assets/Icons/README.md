# Ícones

Um mapa (`icon-manifest.json`), um ícone por função. As telas pedem `icon:<chave>`, nunca um arquivo.

- `ui/` — Microsoft Fluent (MIT), separado por função. `ui/views` e `ui/actions/{back,menu}.svg` são desenhos do projeto.
- `ui/hardware/gpu.svg` e `brands/` — arte própria.

## Trocar um ícone

Substitua o SVG mantendo o nome, ou aponte a chave para outro arquivo no mapa. Recompile.

O ícone segue a cor do tema. São lidos `path`, `line`, `rect`, `circle`, `ellipse` (preenchimento e traço); gradientes e cores do arquivo são ignorados.

`IconMapTests` falha se uma chave usada não existir, se sobrar SVG fora do mapa ou se uma tela citar um arquivo.
