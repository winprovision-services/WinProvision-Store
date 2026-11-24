# Auditoria de textos do WinProvision Store

Snapshot da árvore de trabalho em 24/11/2026. A auditoria é estática. Os totais incluem candidatos C# com alcance a confirmar. A cobertura integral em execução permanece não verificada.

## A. Mecanismo atual e idiomas

- A interface usa literais em XAML, bindings para propriedades, controles criados em C#, composição de mensagens e catálogos JSON embutidos. O NoticeBar liga título, mensagem e texto secundário ao modelo. “Abrir” e “Dispensar aviso” são literais. [NoticeBar.xaml:19](../../src/WinProvision.Store/Controls/NoticeBar.xaml#L19)
- Há quatro dicionários pt-BR em Assets/Localization, para operações, Sobre, avisos e elevação. Office também lê o dicionário de elevação. Core embute catálogos de telas de pacotes e de Office. Há chaves indiretas e texto direto dentro dos catálogos. [WinProvision.Store.csproj:63](../../src/WinProvision.Store/WinProvision.Store.csproj#L63) [OfficePageCatalogService.cs:8](../../src/WinProvision.Store/Services/OfficePageCatalogService.cs#L8) [WinProvision.Core.csproj:69](../../src/WinProvision.Core/WinProvision.Core.csproj#L69) [about-content.json:24](../../src/WinProvision.Store/Assets/about-content.json#L24)
- OperationTextProvider inicia em pt-BR, aceita sobreposições e substitui placeholders. A busca por SetLanguage encontrou implementação e inicialização no produto e uma chamada em testes. Não foi identificado seletor de idioma da interface, outro dicionário de tradução, arquivo fonte .resw ou .resx, nem uso de x:Uid, ResourceLoader ou ResourceManager no escopo. LanguageId em Office integra o pedido de instalação do Office. [OperationTextProvider.cs:18](../../src/WinProvision.Store/Services/OperationTextProvider.cs#L18) [OfficeViewModel.cs:521](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L521)

## B. Totais

Cada distribuição usa **4536 ocorrências** como denominador fixo. Cada literal, variante ou expressão de apresentação é uma ocorrência. Um literal e seu binding contam separadamente. O comprimento é contado em pontos de código Unicode, incluindo espaços, quebras e placeholders. Em bindings e modelos dinâmicos, o comprimento descreve a expressão ou o modelo.

A varredura leu integralmente os arquivos fonte selecionados em src, excluindo testes, ferramentas, executáveis CLI independentes e C# gerado. A revisão de fluxos foi por evidência representativa. Atribuição de área e papel usa arquivo, propriedade, chave e contexto. “Outro” inclui ocorrências cujo papel específico não foi inferido. O campo de reaproveitamento cobre repetições e referências estáticas detectadas.

### Área

| Grupo | Ocorrências |
|---|---:|
| Atualização do aplicativo | 57/4536 |
| Atualizações | 136/4536 |
| Coleções e perfis | 192/4536 |
| Configurações | 779/4536 |
| Conta e backup | 196/4536 |
| Descobrir | 277/4536 |
| Detalhes | 262/4536 |
| Gerenciadores e logs | 401/4536 |
| Histórico de operações | 115/4536 |
| Infraestrutura e componentes compartilhados | 510/4536 |
| Instalados | 141/4536 |
| Instalação pelo catálogo WinProvision | 52/4536 |
| Janela e navegação | 113/4536 |
| NoticeBar | 21/4536 |
| Office | 441/4536 |
| Operações e notificações | 347/4536 |
| Provisionamento e LAN | 399/4536 |
| Sobre | 97/4536 |

### Papel

| Grupo | Ocorrências |
|---|---:|
| ação | 250/4536 |
| erro | 75/4536 |
| notificação | 52/4536 |
| outro | 3237/4536 |
| status | 403/4536 |
| subtítulo | 292/4536 |
| título | 227/4536 |

### Origem

| Grupo | Ocorrências |
|---|---:|
| binding | 398/4536 |
| literal no C# | 2061/4536 |
| literal no XAML | 613/4536 |
| montado em código | 707/4536 |
| recurso | 757/4536 |

## C. Duplicados e quase duplicados

Os IDs remetem ao inventário. O segundo agrupamento desconsidera caixa, pontuação, espaços e nomes de placeholders. A equivalência é lexical.

### Igualdade exata

| Texto | IDs |
|---|---|
| Microsoft Store | 58, 265, 2299, 2309, 2999, 3015, 3025, 3054, 3068, 3071, 3082, 3083, 3084, 3085, 3721, 3724, 3764 |
| Nenhum registro ainda | 1595, 1898, 1903, 1913, 1914, 1916, 1917, 1943, 1955, 2521, 2522, 2523, 3158, 3183, 3195, 3196 |
| O Project exige uma licença separada. | 139, 142, 145, 149, 152, 155, 159, 162, 166, 169, 173, 176, 180, 202, 205 |
| O Visio exige uma licença separada. | 138, 141, 144, 148, 151, 154, 158, 161, 165, 168, 172, 175, 179, 201, 204 |
| Cancelar | 298, 1465, 2061, 2638, 2651, 2656, 2658, 3864, 3912, 3916, 3920, 4078, 4083 |
| Mais recente | 2801, 2802, 2806, 2807, 2811, 2812, 2813, 2814, 2815, 2816, 2818, 2842, 2869 |
| Fechar | 1177, 1466, 1597, 2057, 2088, 3925, 3934, 4533, 4535 |
| WinProvision Store | 366, 1167, 1899, 1901, 2099, 2104, 2141, 2347, 2699 |
| Automática | 2803, 2808, 2809, 2810, 2819, 2843, 2870, 3271 |
| Manifesto | 227, 233, 239, 245, 260, 267, 274, 282 |
| TextFillColorSecondaryBrush | 2115, 2117, 2120, 3829, 3830, 3837, 3848, 3928 |
| Desativado | 1235, 1299, 4269, 4274, 4282, 4288, 4385 |
| Medindo… | 3315, 3317, 3318, 3328, 3329, 3330, 3331 |
| Desinstalar | 292, 342, 1443, 1687, 2639, 2653 |
| Não alterar | 3269, 3270, 3272, 3273, 3276, 3278 |
| OperationDescriptionBackgroundBrush | 1640, 1641, 1642, 1643, 1644, 1645 |
| Outra tarefa | 2211, 2218, 2222, 2530, 2531, 2537 |
| PC Local | 2300, 2301, 2302, 2303, 2310, 3766 |
| application/json | 428, 449, 464, 467, 469 |
| Armazenamento e cache | 1355, 1381, 4227, 4228, 4525 |
| Ativado | 1234, 4268, 4273, 4281, 4287 |
| Coleção | 369, 2879, 2882, 2883, 2973 |
| Importar | 295, 1244, 2640, 2657, 4087 |
| Mais | 1631, 1984, 2005, 2110, 2111 |
| Manutenção agendada | 1314, 1352, 4224, 4225, 4518 |
| Microsoft 365 | 123, 3106, 3218, 3219, 3712 |
| Nenhum aplicativo encontrado | 2878, 2903, 2981, 3012, 3087 |
| Office | 377, 1385, 3128, 4021, 4022 |
| Pesquise para encontrar aplicativos. | 3723, 3726, 3731, 3738, 3748 |
| Selecionar todos | 2886, 2900, 3105, 3767, 3800 |
| Verificar novamente | 345, 1986, 1987, 3245, 4041 |
| Abrir pasta de logs | 1311, 1363, 1632, 4411 |
| Ainda não medido. | 3311, 3312, 3313, 3314 |
| Aplicativos | 380, 1388, 1771, 1772 |
| Captura anterior | 1785, 1786, 1813, 1814 |
| chocolatey | 63, 64, 3162, 3166 |
| Chocolatey | 65, 272, 3163, 3167 |
| DisplayName | 802, 819, 994, 995 |
| Disponível e pronto para ser usado | 2576, 2602, 2605, 2613 |
| Instalado | 206, 207, 1518, 1888 |
| Instalar | 290, 1442, 1682, 1890 |
| Instalação | 26, 1100, 1703, 4407 |
| Instalação interativa | 325, 1873, 2553, 2580 |
| Interface e inicialização | 1354, 4212, 4213, 4523 |
| Limpar | 313, 315, 1350, 3919 |
| Limpar histórico | 3168, 3986, 3987, 4473 |
| Notificações | 1351, 4215, 4462, 4510 |
| Não foi possível medir. | 3323, 3324, 3325, 3326 |
| O valor selecionado não está disponível nesta configuração. | 3110, 3345, 3378, 3393 |
| Operações e downloads | 1316, 1357, 4221, 4512 |
| Opções de instalação | 304, 1473, 1692, 1870 |
| Preferências gerais | 1353, 4209, 4210, 4520 |
| Próxima captura | 1787, 1788, 1815, 1816 |
| Página inicial | 1174, 1379, 2148, 4276 |
| Repassados ao comando WinGet da operação selecionada. Confira os argumentos na prévia antes de executar. | 230, 248, 263, 285 |
| searchMode | 2880, 2985, 3014, 3759 |
| Seguir opções globais do WinGet (desmarque para personalizar este pacote) | 229, 247, 262, 284 |
| tempo esgotado. | 2510, 2511, 2512, 2513 |
| Todas as origens | 2998, 3001, 3003, 3720 |
| Valor inválido em '{key}'; padrão embutido mantido. | 2469, 2470, 2481, 2482 |
| Versão do WinGet | 228, 246, 261, 283 |
| WinGet | 51, 258, 3161, 3165 |
| {filtered} de {total} {packageLabel} | 359, 372, 376, 383 |
| A conexão com o worker COM foi interrompida após inicializar; o resultado é incerto e não haverá repetição automática. | 1113, 1116, 1119 |
| A lista oficial do Office contém um caminho de arquivo inválido. | 774, 781, 782 |
| Aplicativo | 4150, 4154, 4158 |
| Argumentos do Chocolatey | 2588, 2591, 2594 |
| Atualizar | 291, 1685, 3880 |
| Atualizações automáticas | 1436, 2064, 3951 |
| Capturas de tela dos aplicativos | 1373, 1648, 2628 |
| Classificar por: | 363, 1993, 2007 |
| client_id | 473, 2725, 2732 |
| Configurações de Desenvolvedor | 4230, 4231, 4516 |
| Copiar | 1596, 1801, 4334 |
| dd/MM/yyyy HH:mm | 2721, 2825, 3186 |
| dd/MM/yyyy HH:mm:ss | 3201, 3795, 3796 |
| detalhe de versão | 509, 513, 520 |
| Detalhes | 299, 1203, 4303 |
| Detalhes do pacote | 1472, 1655, 1876 |
| error | 1928, 1932, 1939 |
| Escolher imagem local | 3280, 3282, 4116 |
| Excel | 125, 1423, 4137 |
| Excluir coleção | 309, 2966, 3913 |
| Executar como administrador | 1705, 2552, 2579 |
| Exportar | 294, 1243, 4088 |
| HH:mm | 2072, 4202, 4204 |
| Importação cancelada. | 2762, 2774, 2794 |
| Incluído | 912, 915, 954 |
| Incluído com aviso | 953, 955, 2954 |
| Iniciar com o Windows | 1377, 4279, 4283 |
| instalar | 2853, 2929, 3009 |
| label | 2157, 2352, 2358 |
| Mais opções | 1485, 1688, 1689 |
| Microsoft Office | 820, 2306, 3031 |
| Nenhum endereço privado disponível. | 3423, 3424, 3433 |
| Nenhuma imagem selecionada. | 3266, 3291, 3297 |
| Não foi possível aplicar a configuração | 3350, 3384, 3398 |
| Não instalado | 208, 209, 2603 |
| O GitHub retornou uma lista de Gists inválida. | 415, 419, 461 |
| O identificador do pacote Chocolatey é inválido. | 2195, 2232, 2244 |
| O instalador não possui URL HTTPS e SHA-256 válidos. | 946, 1039, 1042 |
| OneDrive | 134, 1434, 4142 |
| OneNote | 128, 1426, 4139 |
| Perfil de provisionamento | 2893, 3265, 3290 |
| Pesquisar nome ou ID | 367, 2105, 2106 |
| Pesquisar nome ou ID… | 2877, 3010, 3758 |
| PowerPoint | 126, 1424, 4138 |
| Preferência aplicada. | 3347, 3380, 3396 |
| Produto | 1394, 3942, 3944 |
| Prévia do comando WinGet no PowerShell | 226, 244, 281 |
| Recarregar | 289, 1982, 2003 |
| Recente | 4148, 4152, 4156 |
| Registro antigo sem dados suficientes | 3171, 3173, 3208 |
| Remoção concluída. | 795, 875, 877 |
| Restaurar padrões | 1312, 1365, 3534 |
| Segoe UI Variable Text, Segoe UI | 1639, 2452, 2485 |
| success | 1926, 1931, 1938 |
| Teams | 131, 1427, 4140 |
| Tentar novamente | 1475, 1990, 3172 |
| Token | 4342, 4344, 4393 |
| WinProvision API | 279, 3765, 4063 |
| WinProvision Elevator | 1358, 4218, 4514 |
| Word | 124, 1422, 4136 |
| Ícones dos aplicativos | 1371, 1646, 2623 |
|             try { | 2254, 2255 |
|         try { | 2253, 2256 |
|  (padrão) | 1230, 3310 |
| -- Informações da tarefa | 705, 1924 |
| -- Saída do processo (STDOUT) | 709, 1933 |
| -NoLogo -NoExit -ExecutionPolicy Bypass -EncodedCommand {encoded} | 2367, 2374 |
| [Exibição limitada a 2 MB; exporte o arquivo para incluir o restante.] | 701, 1942 |
| [saída truncada — excedeu 50 KB] | 702, 1941 |
| [{entry.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm:ss}] {entry.Message} | 2524, 2528 |
| A arquitetura do worker é incompatível com o Windows. Reinstale o WinProvision Store da arquitetura correta. | 695, 696 |
| A confirmação exige um XamlRoot ativo. | 2652, 2654 |
| A Microsoft Store não aceita argumentos personalizados para este pacote. | 242, 270 |
| A pasta Office contém um ponto de redirecionamento; limpeza e fallback cancelados por segurança. | 768, 769 |
| A preferência anterior foi mantida. | 3386, 3399 |
| A resposta da CDN do Office excede o limite esperado. | 789, 790 |
| A resposta excede o limite permitido. | 626, 627 |
| A resposta JSON excede o limite de {maximumBytes} bytes. | 998, 999 |
| A tarefa foi concluída com sucesso | 706, 1927 |
| about.dialog.title | 3832, 3835 |
| Abrir | 1318, 1952 |
| Abrir Pesquisa | 4186, 4187 |
| Access | 129, 1428 |
| Acrylic Thin | 1653, 2695 |
| action.apps | 54, 60 |
| Adicionar fonte | 3242, 4081 |
| Adicionar à coleção | 296, 344 |
| advfirewall firewall delete rule name={Quote(firewallName)} | 2334, 2338 |
| Agenda | 2066, 4181 |
| Agenda desativada. | 3479, 3484 |
| Ainda não verificado | 3101, 3246 |
| Alemão | 1415, 3098 |
| Alvo de remoção ambíguo | 35, 3217 |
| Alvo de remoção divergente | 34, 3216 |
| Alvo de remoção divergente. Confira o ID, a versão instalada e o ProductCode. | 1076, 2394 |
| Ao entrar no Windows | 1255, 2067 |
| Aparência | 4101, 4257 |
| API COM | 2415, 4317 |
| Aplicar alterações | 341, 3103 |
| Aplicativos instalados | 375, 3568 |
| Argumentos | 1728, 1729 |
| Argumentos de atualização personalizados | 2563, 2590 |
| Argumentos de instalação personalizados | 2560, 2587 |
| Argumentos silenciosos | 4436, 4438 |
| Arquitetura | 1405, 3946 |
| Arquitetura para instalar | 2556, 2585 |
| As opções de instalação da Microsoft Store são definidas pelo WinGet. | 243, 271 |
| Atualizando {packageName}... | 1487, 1491 |
| Atualizar catálogo | 4491, 4493 |
| Atualização | 27, 1101 |
| Atualização disponível | 216, 217 |
| Atualização manual | 333, 2058 |
| Atualizações | 382, 3567 |
| Avançado | 4369, 4387 |
| Aviso legal | 1171, 2145 |
| Ação principal locked não pode ser ocultada ou movida: {action.Id}. | 2439, 2445 |
| Ações | 1391, 3964 |
| Backup e restauração | 3873, 3874 |
| Baixar instalador | 1803, 1875 |
| Banner anterior | 1846, 1847 |
| Canal Atual (Prévia) | 25, 1404 |
| Carregamento cancelado. | 3002, 3023 |
| Categoria | 374, 3943 |
| Catálogo '{property}' inválido. | 115, 117 |
| Catálogo Office excede o limite de tamanho. | 2422, 2423 |
| Catálogo WinProvision | 280, 3000 |
| Chave de preferência de cache desconhecida. | 2191, 2193 |
| choco outdated --limit-output | 2506, 2508 |
| Cliente LAN | 4374, 4375 |
| Coleção padrão | 2968, 2974 |
| Conecte o GitHub antes de acessar os arquivos da nuvem. | 417, 429 |
| Configuração de pesquisa inválida ignorada para a página '{page.Name}'. | 2349, 2350 |
| Configurações | 4153, 4165 |
| Configurações do Office | 3941, 4026 |
| Configurações do WinProvision Store | 4207, 4529 |
| Configurações relacionadas | 1294, 4061 |
| Confirmar | 2637, 2650 |
| Confirmar ação | 355, 2620 |
| Conta GitHub | 3854, 3855 |
| Copiar código | 3862, 4340 |
| Copiar link do pacote | 339, 1878 |
| Copiar para a área de transferência | 1891, 1892 |
| Código de conexão | 1451, 4339 |
| Código de retorno: FALHA (0x{(uint)task.ExitCode.Value:X}, {task.ExitCode}) | 712, 1937 |
| Código de retorno: não informado | 710, 1935 |
| Código de retorno: SUCESSO (0) | 711, 1936 |
| Deseja continuar com “{action}”? | 356, 2617 |
| Deseja executar “{action}” para 1 item? | 357, 2615 |
| Deseja executar “{action}” para {count} itens? | 358, 2616 |
| Desfazer operação | 3202, 3978 |
| Desinstalar aplicativo | 1686, 2862 |
| Desinstalar versão anterior ao atualizar | 2555, 2584 |
| Desinstalar {record.PackageName}? | 3175, 3178 |
| Desinstalação de {packageName}... | 1488, 1492 |
| Desmarcar todos | 2899, 3104 |
| details | 2039, 2040 |
| Diariamente | 1257, 2069 |
| Disney+ | 3709, 3719 |
| Domingo | 1272, 2074 |
| Downloads; perguntar a cada lote | 1233, 3309 |
| Elevação não concluída pelo WinProvision Elevator. | 1114, 1117 |
| Erro | 214, 215 |
| Escolha qual seção será aberta quando o WinProvision Store iniciar. | 1380, 4277 |
| Escolher pasta | 1231, 4328 |
| Escopo incompatível | 33, 3215 |
| Escopo incompatível. O WinGet recusou operar sobre a instalação de usuário em contexto administrativo. | 1075, 2396 |
| Estado de elevação v3 inválido. | 510, 567 |
| Este aplicativo já é o produto principal | 3089, 3092 |
| Este aplicativo não faz parte de {_office.SelectedPlan?.DisplayName ?? "este produto"} | 3091, 3094 |
| Este gerenciador não oferece fontes configuráveis. | 2538, 2539 |
| Este gerenciador não oferece gerenciamento de fontes. | 3256, 3258 |
| Este gerenciador não oferece opções reutilizáveis para o pacote. | 250, 288 |
| Executando desinstalação por winget.exe (WinGet CLI). | 1122, 1128 |
| Executável: "{task.Executable}" | 707, 1920 |
| Exibe a galeria de capturas de tela nos detalhes dos pacotes. | 1649, 2629 |
| Exibe os ícones dos pacotes nas listas, nos cartões e nos detalhes. | 1647, 2624 |
| Expandir ou recolher opções de instalação | 1691, 1694 |
| Explorador de Arquivos | 4149, 4164 |
| Exportado para '{Path.GetFileName(path)}' com sucesso. | 3075, 3770 |
| Exportar para um arquivo | 1893, 1894 |
| Exportação cancelada. | 2798, 3076 |
| Fechar (Esc) | 1656, 1657 |
| Filtros | 1980, 2001 |
| Fontes do {name} | 222, 3241 |
| Formato de instalador não suportado para exportação offline. | 943, 945 |
| Francês | 1414, 3097 |
| Geral | 1701, 1702 |
| Gerar novo token | 4353, 4354 |
| Gerencie e provisione aplicativos no Windows com WinGet | 1168, 2142 |
| grant_type | 475, 2734 |
| Habilitado | 1298, 4384 |
| Histórico de operações | 1633, 1900 |
| http delete urlacl url={Quote(urlAclUrl)} | 2333, 2335 |
| Há arquivos em uso. Feche o aplicativo e tente novamente. | 1064, 1558 |
| ID '{app.Id}' copiado para a área de transferência. | 1879, 2989 |
| ID '{package.Id}' copiado para a área de transferência. | 3060, 3762 |
| Idioma | 1389, 3947 |
| Imagem {WallpaperFileName} incorporada ao perfil. | 3287, 3295 |
| Informe o endereço e o token do servidor. | 3430, 3452 |
| Inglês (Estados Unidos) | 1412, 3096 |
| Inno Setup | 2827, 3401 |
| Inspecionar política ativa | 4306, 4307 |
| Instalando | 212, 213 |
| Instalando {packageName}... | 1486, 1490 |
| Instalando... | 1545, 1889 |
| Instalar como administrador | 324, 1872 |
| Instalação cancelada na confirmação do WinProvision Elevator. | 578, 580 |
| Instale o Office antes de desinstalar. | 3102, 3145 |
| Instale, configure e remova o Microsoft Office (Microsoft 365). Desative para ocultá-lo do menu lateral. | 3247, 4023 |
| Início do processo: {start} | 704, 708 |
| JSON incompatível ou indisponível | 421, 2874 |
| Lembrar este servidor neste computador | 4383, 4386 |
| Liberar memória | 1323, 1325 |
| Limpar coleção | 2971, 3917 |
| Limpar instaladores reutilizáveis | 1344, 1346 |
| Limpeza cancelada; parte dos arquivos pode ter sido removida. | 3341, 3343 |
| Link do pacote copiado para a área de transferência. | 1881, 2993 |
| Links úteis | 1173, 2147 |
| Listar atualizações | 2243, 2534 |
| Listar fontes | 2213, 2535 |
| Listar instalados | 2241, 2536 |
| Local padrão do sistema | 2805, 2844 |
| Localização | 1717, 1718 |
| Mica Alt | 1651, 2694 |
| Microsoft 365 Empresarial | 1397, 3107 |
| Microsoft Edge | 4157, 4163 |
| Mostrar token | 3426, 3428 |
| msstore | 56, 57 |
| Método não identificado | 41, 840 |
| Nenhum backup realizado ainda. | 2720, 2723 |
| Nenhum instalador sincronizado ainda. | 3457, 4402 |
| Nome | 346, 4053 |
| Nome de arquivo JSON inválido. | 423, 426 |
| Nome do computador | 4097, 4099 |
| Nova versão | 350, 1664 |
| Não aplicável | 32, 3213 |
| Não confirmado | 31, 1525 |
| Não disponível | 2268, 2826 |
| Não foi possível abrir o navegador. Acesse github.com/login/device manualmente. | 3895, 3896 |
| Não foi possível abrir o PowerShell nem copiar o comando. | 2371, 2377 |
| Não foi possível abrir o PowerShell. O comando foi copiado para a área de transferência. | 2370, 2376 |
| Não foi possível acessar o catálogo. Tente novamente. | 1082, 1583 |
| Não foi possível aplicar a agenda. | 2183, 3481 |
| Não foi possível baixar o instalador de {app.Name}. | 1886, 1887 |
| Não foi possível carregar essa imagem. Tente outro arquivo JPG ou PNG. | 3292, 3296 |
| Não foi possível carregar: {exception.Message} | 1911, 1912 |
| Não foi possível copiar o ID do pacote. | 1880, 2990 |
| Não foi possível copiar o ID. | 3061, 3763 |
| Não foi possível copiar o link do pacote. | 1882, 2994 |
| Não foi possível instalar {app.Name}. Tente novamente. | 2854, 3757 |
| Não foi possível preparar o WinGet | 1155, 1156 |
| Não foi possível salvar esta opção. A preferência anterior foi mantida. | 3584, 3588 |
| Não foi possível salvar. A preferência anterior foi mantida. | 3383, 3397 |
| Não há espaço suficiente em disco. | 1065, 1559 |
| Não há uma edição compatível com o produto e o canal selecionados | 3090, 3093 |
| Não incluído neste produto | 210, 211 |
| O arquivo do CDN excede o tamanho aceito. | 2686, 2687 |
| O arquivo excede 1 MB: {path} | 2486, 2487 |
| O arquivo excede 16 MiB. | 434, 435 |
| O arquivo selecionado não está mais no Gist. | 424, 427 |
| O bloco actions deve ser um array. | 2429, 2436 |
| O catálogo de wallpapers excede o limite permitido. | 2660, 2661 |
| O catálogo WinProvision não oferece opções reutilizáveis para este pacote. | 249, 286 |
| O Chocolatey não oferece opções reutilizáveis para este pacote. | 237, 278 |
| O NUPKG Chocolatey excede o limite de 2 GiB. | 2238, 2239 |
| O script oficial do Chocolatey excede o tamanho permitido. | 2200, 2201 |
| O servidor LAN já está em execução. | 653, 2327 |
| O wallpaper excede o limite de 25 MB. | 2666, 2668 |
| O WinGet não oferece opções reutilizáveis para este pacote. | 231, 264 |
| O WinProvision Store não é afiliado, associado, autorizado, endossado ou patrocinado pela Microsoft Corporation nem pelo projeto WinGet. Microsoft e WinGet são marcas de seus respectivos titulares. | 1172, 2146 |
| Objeto do catálogo excede o tamanho máximo. | 501, 502 |
| Ocultar token | 3425, 3427 |
| Office LTSC | 2307, 3108 |
| OneDrive for Business (legado) | 135, 1432 |
| operations-panel.json actions requires schemaVersion 2. | 2428, 2435 |
| Operação | 29, 3958 |
| Operação cancelada. | 1061, 2490 |
| Operações | 1460, 4073 |
| Opções adicionais de instalação | 1683, 1684 |
| Opções avançadas | 3954, 4060 |
| Opções de atualização | 332, 2063 |
| Opções de desinstalação | 331, 3932 |
| Opções de instalação padrão para pacotes do {name} | 221, 3240 |
| ordering.mode inválido; padrão embutido mantido. | 2461, 2467 |
| Origem | 352, 3961 |
| Os produtos do Office selecionados já estão instalados. | 740, 1539 |
| Outlook | 127, 1425 |
| Outra instalação está em andamento. Aguarde sua conclusão. | 1063, 1557 |
| Padrão | 2548, 2586 |
| Padrão do pacote | 2559, 3243 |
| Papel de parede | 4110, 4111 |
| Pausar rotação automática | 1856, 1857 |
| Permitir versões de pré-lançamento | 2554, 2583 |
| Pesquisa sob demanda | 1375, 4270 |
| Pesquise aplicativos, confira versões e gerencie instalações e atualizações do WinGet em um só lugar. | 1169, 2143 |
| Plano de fundo | 1369, 4263 |
| Português (Brasil) | 1411, 3095 |
| Preferências de notificação | 4216, 4460 |
| Preferências do gerenciador de pacotes | 219, 3233 |
| Processando {packageName}... | 1489, 1493 |
| Procurando atualizações disponíveis... | 3773, 3774 |
| pré-atualização | 849, 865 |
| pré-desinstalação | 852, 868 |
| Prévia do comando Microsoft Store no PowerShell | 238, 266 |
| Próximo banner | 1854, 1855 |
| Publisher | 130, 1429 |
| pós-atualização | 850, 866 |
| pós-desinstalação | 853, 869 |
| Quarta-feira | 1275, 2077 |
| Quinta-feira | 1276, 2078 |
| Recarregar log | 1896, 1897 |
| refresh_token | 476, 477 |
| Registro antigo sem gerenciador | 3204, 3211 |
| Registro antigo sem ID do pacote | 3203, 3210 |
| Registros de operações elevadas | 4310, 4534 |
| Relatar problema ou solicitar recurso | 1176, 2150 |
| Remover do histórico | 3983, 3984 |
| Remover fonte | 3263, 4058 |
| Remover Zone.Identifier deste instalador | 4434, 4435 |
| Remoção completa do Office (RemoveAll) | 2491, 3137 |
| Renomear coleção | 334, 3910 |
| Repassados ao comando Chocolatey da operação. Confira os argumentos na prévia antes de executar. | 236, 277 |
| Repetir operação | 3209, 3980 |
| Repositório | 1175, 2149 |
| Restaurar | 2055, 3930 |
| Restaurar todas | 2056, 3931 |
| Sair do WinProvision Store | 1638, 2123 |
| Salvar | 3911, 4477 |
| Schema de operations-panel.json não suportado: {schema}. | 2464, 2466 |
| schtasks.exe retornou código {result.ExitCode}. | 2184, 2188 |
| Scripts | 1742, 1743 |
| Seguir opções padrão da Microsoft Store para este pacote | 241, 269 |
| Seguir opções padrão do Chocolatey para este pacote | 235, 276 |
| Segunda-feira | 1273, 2075 |
| Segurança | 2979, 4141 |
| Selecionar tudo | 297, 314 |
| Selecione uma pasta de instaladores existente. | 2329, 3440 |
| Semanalmente | 1258, 2070 |
| Servidor LAN | 4319, 4320 |
| Servidor LAN parado. | 3422, 3432 |
| Sexta-feira | 1277, 2079 |
| Sincronizar novamente | 4381, 4382 |
| Skype for Business | 136, 1433 |
| Sobre | 1166, 1637 |
| Sobre o WinProvision Store | 1165, 2140 |
| Status | 353, 3962 |
| Status de {name} | 220, 3238 |
| Sua coleção está vazia | 2884, 2904 |
| Sábado | 1278, 2080 |
| Tema do aplicativo | 1367, 4258 |
| Terça-feira | 1274, 2076 |
| Todas as versões e edições do Microsoft Office serão removidas do computador. | 2863, 3040 |
| Todos os gerenciadores | 3157, 3197 |
| toggle | 2542, 2626 |
| Token do servidor | 4347, 4396 |
| Token do servidor, oculto | 4345, 4394 |
| UnparsedLine | 2525, 2527 |
| Usuário | 2549, 4159 |
| Vazio por padrão; use apenas argumentos confiáveis. São enviados à linha de comando do WinGet. | 2562, 2565 |
| Ver mais aplicativos da Microsoft Store | 1864, 1865 |
| Ver mais aplicativos populares | 1860, 1861 |
| Verificando… | 1304, 3508 |
| Verificar atualizações | 1302, 1636 |
| Verificar e apenas avisar | 1281, 2083 |
| Versão | 349, 3960 |
| Versão do Chocolatey | 234, 275 |
| Versão do produto | 240, 268 |
| Versão não informada | 2212, 2577 |
| Visualizar registros | 2570, 2599 |
| Visível | 1419, 3099 |
| Você instalou a versão {value} do WinProvision Store | 1170, 2144 |
| Voltar às categorias de configurações | 4205, 4206 |
| Widgets | 4143, 4177 |
| windows defender | 2289, 2316 |
| windows firewall | 2290, 2319 |
| windows security | 2288, 2318 |
| winget | 62, 3164 |
| winget.exe indisponível. | 1138, 2417 |
| {activity}... | 859, 860 |
| {downloaded} baixado(s); falha em {failures.Count}: {string.Join(", ", failures)}. | 2935, 3073 |
| {downloaded} instalador(es) baixado(s) em {folder}. | 2934, 3072 |
| {item.Name} enviado à fila de operações. | 2921, 2928 |
| {selected} selecionado | 364, 2023 |
| {selected} selecionados | 365, 2024 |
| {total} {packageLabel} na coleção atual | 362, 370 |

### Quase duplicados

| Variantes | IDs |
|---|---|
| A atualização disponível de "{appName}" não se aplica à instalação atual. · A atualização disponível de "{packageName}" não se aplica à instalação atual. | 1078, 1578 |
| A instalação de {appName} foi cancelada pelo usuário. · A instalação de {packageName} foi cancelada pelo usuário. | 1071, 1572 |
| A verificação de segurança de "{appName}" falhou. O instalador não foi executado. · A verificação de segurança de "{packageName}" falhou. O instalador não foi executado. | 1080, 1581 |
| Abrir pesquisa · Abrir Pesquisa | 2107, 4186, 4187 |
| Adicionar à coleção · Adicionar à Coleção | 296, 344, 1819 |
| Ainda não verificado · Ainda não verificado. | 3101, 3246, 3507 |
| Aplicar atualização · Aplicar atualização? | 1307, 3518 |
| Argumentos silenciosos inválidos para '{request.File}'. · Argumentos silenciosos inválidos para {installer.File}. | 601, 677 |
| Arquitetura · Arquitetura: | 1405, 1722, 3946 |
| Atualizar · atualizar | 291, 1685, 2859, 3880 |
| Atualização · atualização | 27, 867, 1101 |
| Atualização manual ·  Atualização manual —  | 333, 2058, 3786 |
| Atualizações para '{id}' restauradas. · Atualizações para '{entry.AppId}' restauradas. | 3051, 3052 |
| automática · Automática | 854, 2803, 2808, 2809, 2810, 2819, 2843, 2870, 3271 |
| Baixando… · Baixando... | 1306, 1541 |
| Baixando instalador {index + 1} de {selected.Count}: {item.Name}… · Baixando instalador {index + 1} de {selected.Length}: {package.Name}… | 2933, 3070 |
| Baixando pacotes — {value}% · Baixando pacotes — {value} | 1549, 1550 |
| Baixando... {value}% · Baixando {selectedFile.FileName}... · Baixando {option.FileName}... | 1540, 2763, 3286 |
| calendário · Calendário | 3603, 4135 |
| chocolatey · Chocolatey | 63, 64, 65, 272, 3162, 3163, 3166, 3167 |
| Comando desconhecido '{definition.CommandId}'. · Comando desconhecido '{item.CommandId}'. | 2122, 2129 |
| Concluída · concluída | 30, 2499 |
| Depuração · depuração | 2529, 3617 |
| description · Description | 489, 2226 |
| Desinstalar · desinstalar | 292, 342, 1443, 1687, 2401, 2639, 2653 |
| Desinstalar aplicativo · Desinstalar aplicativo? | 1686, 2862, 3039 |
| Desinstalar {app.Name}? · Desinstalar {record.PackageName}? | 2864, 3175, 3178 |
| Desinstalação · desinstalação | 28, 870 |
| Elevação recusada. · elevação recusada | 2397, 2495 |
| Escolher pasta · Escolher pasta... | 1231, 1724, 4328 |
| Escopo incompatível · escopo incompatível | 33, 2494, 3215 |
| Esta operação não pode ser repetida. · Esta operação não pode ser repetida | 2454, 3212 |
| Estado divergente. · estado divergente · Estado divergente | 2399, 2497, 3214 |
| Este computador · Este Computador | 2873, 4124 |
| Falha ao instalar {packageName} · Falha ao instalar {app.Name}. | 1499, 3756 |
| Falha ao remover {packageName} ·  Falha ao remover: {string.Join(", ", failures)}. | 1501, 3034 |
| Gerenciador de pacotes · Gerenciador de pacotes: | 287, 1677 |
| Hash ✓ · Hash — | 4419, 4420 |
| http ·   HTTP  | 2992, 4367 |
| http delete urlacl url={Quote(urlAclUrl)} · http delete urlacl url={Quote(_transport.GetListenerPrefix(port))} | 2333, 2335, 2339 |
| ID '{app.Id}' copiado para a área de transferência. · ID “{id}” copiado para a área de transferência. · ID '{package.Id}' copiado para a área de transferência. | 1879, 2936, 2989, 3060, 3762 |
| Importar configurações · Importar configurações? | 1226, 1245 |
| Instalado · · Instalado | 206, 207, 1518, 1831, 1888 |
| Instalador de {app.Name} baixado. · Instalador de {package.Name} baixado. | 1885, 2986 |
| Instalando · Instalando… · Instalando... | 212, 213, 1514, 1545, 1889 |
| Instalando {packageName}... · Instalando... {value}% · Instalando {validRequest.Plan.DisplayName}… | 1486, 1490, 1544, 2924 |
| Instalar · instalar | 290, 1442, 1682, 1890, 2853, 2929, 3009 |
| Instalação · instalação | 26, 871, 1100, 1703, 4407 |
| Início do processo: {start} · Início do processo: {task.StartedAt.ToLocalTime():dd/MM/yyyy HH:mm:ss} | 704, 708, 1922 |
| Licença: · Licença | 1672, 3846 |
| Limpar coleção? · Limpar coleção | 2969, 2971, 3917 |
| Limpar instaladores reutilizáveis · Limpar instaladores reutilizáveis? | 1344, 1346, 1348 |
| Mais · Mais  › | 1631, 1984, 2005, 2110, 2111, 4146 |
| microsoft edge · Microsoft Edge | 2314, 4157, 4163 |
| Microsoft Store · microsoft store | 58, 265, 2299, 2309, 2320, 2999, 3015, 3025, 3054, 3068, 3071, 3082, 3083, 3084, 3085, 3721, 3724, 3764 |
| Multimídia · multimídia | 2978, 3640 |
| Notas de lançamento · Notas de lançamento: | 1635, 1807 |
| Nova versão · nova versão | 350, 1664, 2176 |
| Não aplicável · não aplicável | 32, 2496, 3213 |
| Não confirmado · · Não confirmado | 31, 1525, 1832 |
| Não foi possível alterar as atualizações em segundo plano: {result.Message} · Não foi possível alterar as atualizações em segundo plano: {ex.Message} | 3826, 3827 |
| Não foi possível aplicar a agenda. · Não foi possível aplicar a agenda | 2183, 3481, 3487 |
| Não foi possível aplicar a configuração · Não foi possível aplicar a configuração. | 3350, 3384, 3398, 3553 |
| Não foi possível atualizar "{packageName}". Tente novamente. · Não foi possível atualizar {app.Name}. Tente novamente. | 1585, 2860 |
| Não foi possível baixar "{appName}". Tente novamente. · Não foi possível baixar "{packageName}". Tente novamente. | 1079, 1580 |
| Não foi possível iniciar o instalador '{executable}'. · Não foi possível iniciar o instalador: {ex.Message} | 631, 1019 |
| Não foi possível instalar "{packageName}". Tente novamente. · Não foi possível instalar {app.Name}. Tente novamente. | 1584, 2854, 3757 |
| Não há instalador compatível com este computador para "{appName}". · Não há instalador compatível com este computador para "{packageName}". | 1074, 1577 |
| O módulo installers contém o arquivo duplicado '{installerPath}'. · O módulo installers contém o arquivo duplicado {installer.File}. | 656, 664 |
| O sistema bloqueou a operação para "{appName}". · O sistema bloqueou a operação para "{packageName}". | 1073, 1576 |
| Objeto de exceção não gerenciado: {args.ExceptionObject} · Objeto de exceção não gerenciado: {exceptionObject ?? "null"} | 1152, 2682 |
| Office · office | 377, 1385, 2133, 3128, 4021, 4022 |
| Operação · Operação: | 29, 1915, 3958 |
| Operação concluída. · Operação concluída | 569, 1453 |
|  (padrão) · Padrão · padrão | 1230, 2548, 2586, 3310, 3359 |
| personalização · Personalização | 3635, 4100 |
| Pesquisar nome ou ID · Pesquisar nome ou ID… | 367, 2105, 2106, 2877, 3010, 3758 |
| Pesquise para encontrar aplicativos · Pesquise para encontrar aplicativos. | 2982, 3723, 3726, 3731, 3738, 3748 |
| {activity}... · {packageName} · {0:F1} · {selected} · {action} · {count} · {size} · {files} · {value} | 859, 860, 1508, 1838, 2025, 2618, 2619, 3336, 3338, 3844 |
| {_app.Name} adicionado à coleção '{tabTitle}'. · {item.Name} adicionado à coleção {_collections.SelectedProfile?.Title}. | 2847, 3005 |
| {imported} coleção(ões) importada(s) de {selected.FileName}. · {imported} coleção(ões) importada(s) de {Path.GetFileName(path)}. | 2773, 2793 |
| {InstallerExitCodes.Describe(code)} Código: {code}. · {InstallerExitCodes.Describe(exitCode)} Código: {exitCode}. · {InstallerExitCodes.Describe(exitCode)} Código {exitCode}. | 992, 993, 1016 |
| {selected} de {total} aplicativos · {status} · {SelectedCount} de {ApplicableCount} aplicativos · {(_office.HasInstalledProducts ? CatalogState("installed") : CatalogState("notInstalled"))} | 378, 3086 |
| {app.Name} instalado. · {item.Name} instalado. | 2850, 3007 |
| {packageName} instalado com sucesso · {request.Plan.DisplayName} instalado com sucesso. · {app.Name} instalado com sucesso. | 1494, 3123, 3754 |
| "{appName}" não está instalado. · "{packageName}" não está instalado. | 1067, 1565 |
| "{appName}" não foi encontrado no catálogo. Atualize a lista e tente novamente. · "{packageName}" não foi encontrado no catálogo. Atualize a lista e tente novamente. | 1068, 1566 |
| {row.Version} → {row.NewVersion} · {row.Name}, {row.Status} · [{entry.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm:ss}] {entry.Message} · {backupStatus} {StatusText} · {deletionStatus} {StatusText} · {item.Name}: {result.Output} · {(applyChanges ? "Aplicando alterações em" : "Instalando")} {request.Plan.DisplayName}... · {app.Name}: {result.Output} · {entry.AppId}  ·  {entry.Version} | 2043, 2044, 2524, 2528, 2754, 2789, 3008, 3122, 3755, 3929 |
| {legacy.KindLabel} · {SensitiveDataRedactor.Redact(legacy.AppName)} — {legacy.StateLabel}{Environment.NewLine} · [{entry.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm:ss}] [{LocalizeLevel(entry.Level)}] {entry.Category}: {entry.Message} | 843, 2526 |
| "{appName}" requer permissão de administrador. · "{packageName}" requer permissão de administrador. | 1069, 1567 |
| {selected} selecionado · {option.FileName} selecionado. | 364, 2023, 3288 |
| Página inicial · Página Inicial: | 1174, 1379, 1666, 2148, 4276 |
| Restaurar padrões · Restaurar padrões? | 1312, 1365, 3532, 3534 |
| Saída: {result.Output} · Saída — {packageName} | 743, 1594 |
| Segurança · segurança | 2979, 3659, 4141 |
| Status · status | 353, 2028, 3962 |
| tempo esgotado. · tempo esgotado | 2510, 2511, 2512, 2513, 3780 |
|         try { ·             try { ·     try { | 2253, 2254, 2255, 2256, 2257 |
| Usuário · usuário | 2549, 3358, 4159 |
| Utilitários · utilitários | 2977, 3627 |
| Versão · Versão: | 349, 1793, 3960 |
| Versão: {descriptor.Status.Version} · Versão {AppUpdateService.GetCurrentVersion().ToString(3)} | 3254, 3501 |
| windows terminal · Windows Terminal | 2315, 3718 |
| WinGet · winget | 51, 62, 258, 3161, 3164, 3165 |
| Ícone desconhecido '{key}'. · Ícone desconhecido: {iconId} | 109, 2443 |
|  (Última verificação: {_lastChecked:dd/MM/yyyy HH:mm:ss}) · Última verificação: {DateTime.Now:dd/MM/yyyy HH:mm:ss} · Última verificação: {(status.LastVerified?.ToLocalTime().ToString("g") ?? "não verificado")} | 3021, 3252, 3364 |

## D. Composição e tradução

- A confirmação de Office interpola produto, arquitetura, idioma, canal e listas. Rótulos, ordem, quebras de linha, fallback “nenhum” e separador por vírgula estão na própria mensagem. [OfficeViewModel.cs:564](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L564)
- Instalados concatena complementos de falha e de escopo ao resumo. Coleções usa “baixado(s)” e agrega nomes com vírgulas. Contagem, flexão e pontuação dependem dos ramos. [InstalledPackagesViewModel.cs:354](../../src/WinProvision.Store/ViewModels/InstalledPackagesViewModel.cs#L354) [CollectionsViewModel.cs:1013](../../src/WinProvision.Store/ViewModels/CollectionsViewModel.cs#L1013)
- Operações tem variantes one/other e substituição de tokens. “{packageName} instalado com sucesso” tem gênero fixo. A posição na fila usa cultura invariável. [operations.pt-BR.json:3](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L3) [operations.pt-BR.json:43](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L43) [OperationTextProvider.cs:131](../../src/WinProvision.Store/Services/OperationTextProvider.cs#L131) [OperationsViewModel.cs:145](../../src/WinProvision.Store/ViewModels/OperationsViewModel.cs#L145)
- Backup usa “coleção(ões)” e “aplicativo(s)”. Detalhes e histórico fixam dd/MM/yyyy HH:mm, com CurrentCulture em detalhes e InvariantCulture na exportação do histórico. Descobrir usa N0 para o total do catálogo. [CloudBackupFileRow.cs:19](../../src/WinProvision.Store/ViewModels/CloudBackupFileRow.cs#L19) [AppDetailsViewModel.cs:490](../../src/WinProvision.Store/ViewModels/AppDetailsViewModel.cs#L490) [OperationHistoryViewModel.cs:212](../../src/WinProvision.Store/ViewModels/OperationHistoryViewModel.cs#L212) [HomeViewModel.cs:109](../../src/WinProvision.Store/ViewModels/HomeViewModel.cs#L109)

## E. Estados técnicos

| Estado ou dado | Conversão e apresentação |
|---|---|
| BlockedByPolicy | InstallerExitCodes classifica códigos como 1625 e 0x80070659. WingetErrorTranslator tem frase própria. OperationsViewModel seleciona a chave operations.failure.blockedByPolicy e OperationRunner registra o bloqueio anterior ao início na saída. [InstallerExitCodes.cs:41](../../src/WinProvision.Core/Services/InstallerExitCodes.cs#L41) [WingetErrorTranslator.cs:180](../../src/WinProvision.Core/Services/WingetErrorTranslator.cs#L180) [OperationsViewModel.cs:186](../../src/WinProvision.Store/ViewModels/OperationsViewModel.cs#L186) [operations.pt-BR.json:125](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L125) [OperationRunner.cs:883](../../src/WinProvision.Core/Services/OperationRunner.cs#L883) |
| ElevationCanceled | ElevatedProcessRunner converte o cancelamento. O adaptador modular mapeia recusa de elevação. O tradutor geral tem mensagem própria, a fila distingue quatro ações e Office tem “Elevação cancelada pelo usuário.” [ElevatedProcessRunner.cs:56](../../src/WinProvision.Core/Services/ElevatedProcessRunner.cs#L56) [ModularWinGetStoreAdapter.cs:195](../../src/WinProvision.Store/Services/ModularWinGetStoreAdapter.cs#L195) [WingetErrorTranslator.cs:168](../../src/WinProvision.Core/Services/WingetErrorTranslator.cs#L168) [OperationsViewModel.cs:184](../../src/WinProvision.Store/ViewModels/OperationsViewModel.cs#L184) [operations.pt-BR.json:117](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L117) [OfficeDeploymentToolService.cs:1080](../../src/WinProvision.Core/Services/Office/OfficeDeploymentToolService.cs#L1080) |
| Escopo incompatível | O adaptador modular classifica o código, OperationRunner escolhe OperationState.IncompatibleScope, a fila e o histórico têm rótulos próprios, o tradutor tem uma frase e Instalados concatena um resumo próprio. [ModularWinGetStoreAdapter.cs:178](../../src/WinProvision.Store/Services/ModularWinGetStoreAdapter.cs#L178) [OperationRunner.cs:526](../../src/WinProvision.Core/Services/OperationRunner.cs#L526) [OperationsViewModel.cs:229](../../src/WinProvision.Store/ViewModels/OperationsViewModel.cs#L229) [OperationHistoryEntry.cs:33](../../src/WinProvision.Core/Models/OperationHistoryEntry.cs#L33) [WingetErrorTranslator.cs:187](../../src/WinProvision.Core/Services/WingetErrorTranslator.cs#L187) [InstalledPackagesViewModel.cs:357](../../src/WinProvision.Store/ViewModels/InstalledPackagesViewModel.cs#L357) |
| Códigos e saída bruta | OperationRunner repassa result.Output em alguns ramos e chama ToMessage em outro. Detalhes e Coleções também chamam o tradutor. O diálogo de saída recebe texto, o visualizador de logs apresenta STDERR e Detalhes concatena mensagens de exceção em falhas de consulta. [OperationRunner.cs:522](../../src/WinProvision.Core/Services/OperationRunner.cs#L522) [OperationRunner.cs:935](../../src/WinProvision.Core/Services/OperationRunner.cs#L935) [AppDetailsViewModel.cs:880](../../src/WinProvision.Store/ViewModels/AppDetailsViewModel.cs#L880) [CollectionsViewModel.cs:921](../../src/WinProvision.Store/ViewModels/CollectionsViewModel.cs#L921) [OperationOutputDialog.cs:20](../../src/WinProvision.Store/Controls/OperationOutputDialog.cs#L20) [ManagerLogViewer.xaml.cs:293](../../src/WinProvision.Store/Controls/ManagerLogViewer.xaml.cs#L293) [AppDetailsViewModel.cs:396](../../src/WinProvision.Store/ViewModels/AppDetailsViewModel.cs#L396) |
| Toast Windows | O serviço usa título e mensagem da notificação. A política de categorias do Core determina quando pode selecionar o canal WindowsToast. [WindowsAppNotificationService.cs:68](../../src/WinProvision.Store/Services/WindowsAppNotificationService.cs#L68) [Notifications.cs:129](../../src/WinProvision.Core/Services/Notifications.cs#L129) |

## F. Jargão técnico

| Termo | Área | Evidência |
|---|---|---|
| Elevator | Configurações | WinProvision Elevator [SettingsPage.xaml:72](../../src/WinProvision.Store/Views/SettingsPage.xaml#L72) |
| COM | Configurações | API COM [SettingsPage.xaml:372](../../src/WinProvision.Store/Views/SettingsPage.xaml#L372) |
| hash / SHA-256 | Configurações | Hash ✓ [SettingsPage.xaml:560](../../src/WinProvision.Store/Views/SettingsPage.xaml#L560) |
| ACL | Provisionamento e LAN | Servidor parado; regra de firewall e URL ACL removidas. [SettingsViewModel.Lan.cs:434](../../src/WinProvision.Store/ViewModels/SettingsViewModel.Lan.cs#L434) |
| escopo | Detalhes | Escopo e arquitetura [AppDetailsOverlay.xaml:463](../../src/WinProvision.Store/Controls/AppDetailsOverlay.xaml#L463) |
| PID | Diagnóstico e atualização | Arquivo de diagnóstico registra o PID e o coordenador de atualização tem uma exceção com o termo. A exibição dessa exceção na interface ficou sem confirmação. [App.WinGetHostInspection.cs:24](../../src/WinProvision.Store/App.WinGetHostInspection.cs#L24) [DeferredAppUpdate.cs:106](../../src/WinProvision.Core/Services/DeferredAppUpdate.cs#L106) |
| STDERR | Gerenciadores e logs | -- Erro do processo (STDERR) [ManagerLogViewer.xaml.cs:293](../../src/WinProvision.Store/Controls/ManagerLogViewer.xaml.cs#L293) |
| MSI / Click-to-Run | Office | Escolha uma edição compatível com implantação Click-to-Run. [elevation-settings.pt-BR.json:218](../../src/WinProvision.Store/Assets/Localization/elevation-settings.pt-BR.json#L218) |
| Force Uninstall | Operações e notificações | Falha no Force Uninstall. [operations.pt-BR.json:87](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L87) |

## G. Textos longos e explicativos

Os rankings cobrem mensagens editoriais e modelos identificados, com deduplicação literal. O comprimento é o do modelo. A seleção dos explicativos prioriza instruções, efeitos, condições e restrições, com até três exemplos por área.

### 20 mais longos

| # | Tela ou cenário | Caracteres | Texto e fonte |
|---:|---|---:|---|
| 1 | Office | 542 | Produto: {request.Plan.DisplayName}<br>Arquitetura: {request.Architecture} bits<br>Idioma: {request.LanguageId}<br>Canal: {request.ChannelOverride ?? request.Plan.Channel ?? "determinado pela licença"}<br>Aplicativos excluídos: {(request.ExcludedApps.Count == 0 ? "nenhum" : string.Join(", ", request.ExcludedApps))}<br>Produtos adicionais: {(request.AdditionalProducts?.Count &gt; 0 ? string.Join(", ", request.AdditionalProducts.Select(item =&gt; item.DisplayName)) : "nenhum")}<br><br>O Office Click-to-Run poderá fechar aplicativos do Office durante a configuração. [OfficeViewModel.cs:564](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L564) |
| 2 | Configurações | 305 | Serão restaurados o tema, o plano de fundo, as preferências visuais de pacotes, a página inicial, a inicialização do Windows e os métodos de instalação e atualização. Preferências de notificações, manutenção agendada, gerenciadores de pacotes, configurações portáteis e dados de conta não serão alterados. [SettingsViewModel.Operations.cs:321](../../src/WinProvision.Store/ViewModels/SettingsViewModel.Operations.cs#L321) |
| 3 | Configurações | 274 | A verificação ocorre quando a imagem é carregada novamente do disco. Se a rede falhar, uma cópia válida com até 60 dias pode ser reutilizada. A limpeza automática remove arquivos antigos e os menos usados para respeitar o limite; o cache em memória é ajustado ao computador. [elevation-settings.pt-BR.json:165](../../src/WinProvision.Store/Assets/Localization/elevation-settings.pt-BR.json#L165) |
| 4 | Provisionamento e LAN | 246 | {count} instaladores serão verificados novamente e executados em sequência após uma única autorização do WinProvision Elevator. {unsignedCount} não têm assinatura digital válida. Confira os argumentos silenciosos e os detalhes antes de continuar. [SettingsViewModel.Lan.cs:794](../../src/WinProvision.Store/ViewModels/SettingsViewModel.Lan.cs#L794) |
| 5 | Instalação pelo catálogo WinProvision | 245 | O catálogo do instalador está temporariamente desatualizado: o fornecedor já entrega bytes diferentes para a URL publicada. O arquivo foi descartado sem instalação; tente novamente após a próxima sincronização do catálogo. Detalhes: {ex.Message} [WinProvisionApiService.cs:682](../../src/WinProvision.Core/Services/WinProvisionApiService.cs#L682) |
| 6 | Configurações | 209 | Não foi possível ler a política do WinProvision Elevator (arquivo corrompido, em uso ou sem permissão); a elevação foi bloqueada por segurança. Salve a opção novamente em Configurações → WinProvision Elevator. [ElevationPreferencesService.cs:105](../../src/WinProvision.Core/Services/ElevationPreferencesService.cs#L105) |
| 7 | Office | 206 | Instalação MSI não compatível com as opções desta página: {string.Join(", ", unsupported)}. A instalação e a alteração de configuração estão desativadas; a remoção usará a ferramenta oficial de recuperação. [OfficeViewModel.cs:746](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L746) |
| 8 | Sobre | 197 | O WinProvision Store não é afiliado, associado, autorizado, endossado ou patrocinado pela Microsoft Corporation nem pelo projeto WinGet. Microsoft e WinGet são marcas de seus respectivos titulares. [about.pt-BR.json:9](../../src/WinProvision.Store/Assets/Localization/about.pt-BR.json#L9) |
| 9 | Operações e notificações | 195 | O arquivo substituirá preferências gerais e de operações, notificações, tema, manutenção agendada e opções de inicialização do Windows. Credenciais, coleções e dados da conta não serão alterados. [elevation-settings.pt-BR.json:69](../../src/WinProvision.Store/Assets/Localization/elevation-settings.pt-BR.json#L69) |
| 10 | Infraestrutura e componentes compartilhados | 192 | Motor: 0x{unchecked((uint)raw):X8} ({result?.Category}). Catálogo composto: antes={DescribeObservation(before)}, depois={DescribeObservation(after)}, alvo={options.Version ?? "não informado"}. [ModularWinGetStoreAdapter.cs:182](../../src/WinProvision.Store/Services/ModularWinGetStoreAdapter.cs#L182) |
| 11 | Configurações | 191 | Remove índices, detalhes e métricas locais. A próxima consulta poderá precisar de internet. Para apenas buscar dados recentes, use Atualizar catálogo; imagens e instaladores não são apagados. [SettingsPage.xaml:769](../../src/WinProvision.Store/Views/SettingsPage.xaml#L769) |
| 12 | Sobre | 187 | Todas as marcas, nomes de produtos e logos pertencem aos seus respectivos proprietários e são usados apenas para identificação. O WinProvision Store não é afiliado nem endossado por eles. [about-content.json:27](../../src/WinProvision.Store/Assets/about-content.json#L27) |
| 13 | Office | 176 | Configuração Microsoft 365 para uso pessoal e familiar. Personal, Family e Premium usam este Product ID do ODT; a assinatura e seus benefícios são vinculados à conta Microsoft. [OfficePlan.cs:83](../../src/WinProvision.Core/Models/Office/OfficePlan.cs#L83) |
| 14 | Operações e notificações | 176 | escopo não declarado pelo manifesto; requestedScope={selection.RequestedScope ?? "none"}; effectiveScope={selection.Scope ?? "none"}; action=preserve-request-or-installed-scope [WinGetComOperationService.cs:234](../../src/WinProvision.PackageManagement/WinGetComOperationService.cs#L234) |
| 15 | Conta e backup | 176 | Excluir '{selected.FileName}' do Gist {selected.GistId}? Esta ação não apaga as coleções deste computador. Se for o backup principal, o próximo backup poderá criá-lo novamente. [AccountSyncViewModel.cs:452](../../src/WinProvision.Store/ViewModels/AccountSyncViewModel.cs#L452) |
| 16 | Conta e backup | 174 | Excluir permanentemente todos os Gists de backup e bootstrap criados pelo WinProvision nesta conta GitHub? Os backups locais e as coleções deste computador serão preservados. [AccountSyncViewModel.cs:481](../../src/WinProvision.Store/ViewModels/AccountSyncViewModel.cs#L481) |
| 17 | Configurações | 173 | Incluídos: preferências, operações e manutenção agendada. Excluídos: credenciais, coleções e dados de conta. A importação também atualiza opções de inicialização do Windows. [elevation-settings.pt-BR.json:52](../../src/WinProvision.Store/Assets/Localization/elevation-settings.pt-BR.json#L52) |
| 18 | Conta e backup | 172 | {file.CollectionCount} coleção(ões) · {file.AppCount} aplicativo(s) · {(file.CreatedAt is { } date ? date.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "data desconhecida")} [CloudBackupFileRow.cs:19](../../src/WinProvision.Store/ViewModels/CloudBackupFileRow.cs#L19) |
| 19 | Configurações | 171 | Arquivo de preferências: {Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvisionStoreWinUI3", "elevation-preferences.json")} [SettingsViewModel.Elevation.cs:281](../../src/WinProvision.Store/ViewModels/SettingsViewModel.Elevation.cs#L281) |
| 20 | Office | 166 | Plano salvo pela página Office. Apps incluídos: {(appsSummary.Length == 0 ? "nenhum aplicativo selecionado" : appsSummary)}. Produtos adicionais: {additionalSummary}. [OfficeViewModel.cs:618](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L618) |

### 20 mais explicativos

| # | Tela ou cenário | Caracteres | Texto e fonte |
|---:|---|---:|---|
| 1 | Configurações | 274 | A verificação ocorre quando a imagem é carregada novamente do disco. Se a rede falhar, uma cópia válida com até 60 dias pode ser reutilizada. A limpeza automática remove arquivos antigos e os menos usados para respeitar o limite; o cache em memória é ajustado ao computador. [elevation-settings.pt-BR.json:165](../../src/WinProvision.Store/Assets/Localization/elevation-settings.pt-BR.json#L165) |
| 2 | Configurações | 191 | Remove índices, detalhes e métricas locais. A próxima consulta poderá precisar de internet. Para apenas buscar dados recentes, use Atualizar catálogo; imagens e instaladores não são apagados. [SettingsPage.xaml:769](../../src/WinProvision.Store/Views/SettingsPage.xaml#L769) |
| 3 | Configurações | 305 | Serão restaurados o tema, o plano de fundo, as preferências visuais de pacotes, a página inicial, a inicialização do Windows e os métodos de instalação e atualização. Preferências de notificações, manutenção agendada, gerenciadores de pacotes, configurações portáteis e dados de conta não serão alterados. [SettingsViewModel.Operations.cs:321](../../src/WinProvision.Store/ViewModels/SettingsViewModel.Operations.cs#L321) |
| 4 | Office | 114 | Configuração de {plan.DisplayName} salva na coleção ativa. Use Coleções para revisar o perfil antes da instalação. [OfficeViewModel.cs:626](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L626) |
| 5 | Provisionamento e LAN | 246 | {count} instaladores serão verificados novamente e executados em sequência após uma única autorização do WinProvision Elevator. {unsignedCount} não têm assinatura digital válida. Confira os argumentos silenciosos e os detalhes antes de continuar. [SettingsViewModel.Lan.cs:794](../../src/WinProvision.Store/ViewModels/SettingsViewModel.Lan.cs#L794) |
| 6 | Sobre | 187 | Todas as marcas, nomes de produtos e logos pertencem aos seus respectivos proprietários e são usados apenas para identificação. O WinProvision Store não é afiliado nem endossado por eles. [about-content.json:27](../../src/WinProvision.Store/Assets/about-content.json#L27) |
| 7 | Conta e backup | 176 | Excluir '{selected.FileName}' do Gist {selected.GistId}? Esta ação não apaga as coleções deste computador. Se for o backup principal, o próximo backup poderá criá-lo novamente. [AccountSyncViewModel.cs:452](../../src/WinProvision.Store/ViewModels/AccountSyncViewModel.cs#L452) |
| 8 | Detalhes | 164 | Scripts locais do PowerShell. Executam como o usuário atual, sem elevação automática, antes/depois da operação selecionada. Cada script tem limite de cinco minutos. [AppDetailsOverlay.xaml:525](../../src/WinProvision.Store/Controls/AppDetailsOverlay.xaml#L525) |
| 9 | Janela e navegação | 145 | WinGet não está disponível. Abra Gerenciadores de pacotes e selecione Verificar novamente para tentar provisionar winget-cli e suas dependências. [App.xaml.cs:190](../../src/WinProvision.Store/App.xaml.cs#L190) |
| 10 | Instalação pelo catálogo WinProvision | 142 | O catálogo não declara argumentos silenciosos para este instalador. Ele será iniciado de forma interativa e poderá exibir suas próprias telas. [WinProvisionApiService.cs:570](../../src/WinProvision.Core/Services/WinProvisionApiService.cs#L570) |
| 11 | Office | 125 | Aplicativos opcionais do produto, desmarcados por padrão. Podem ser selecionados quando estiverem disponíveis para o produto. [office-catalog.json:1](../../src/WinProvision.Core/Models/office-catalog.json#L1) |
| 12 | Atualizações | 101 | Nenhum app foi incluído ainda. Use o menu de contexto em Aplicativos instalados para selecionar apps. [UpdatesViewModel.cs:771](../../src/WinProvision.Store/ViewModels/UpdatesViewModel.cs#L771) |
| 13 | Conta e backup | 101 | Faça backup da coleção selecionada. Para importar ou exportar JSON e importar da nuvem, use Coleções. [AccountSyncPage.xaml:136](../../src/WinProvision.Store/Views/AccountSyncPage.xaml#L136) |
| 14 | Sobre | 99 | Marcas da Microsoft Corporation, usadas apenas para identificar produtos. Sem afiliação ou endosso. [about-content.json:70](../../src/WinProvision.Store/Assets/about-content.json#L70) |
| 15 | NoticeBar | 84 | O token é transmitido sem criptografia. Use o servidor apenas em uma rede confiável. [notices.pt-BR.json:8](../../src/WinProvision.Store/Assets/Localization/notices.pt-BR.json#L8) |
| 16 | Atualizações | 73 | Ignorar a verificação de hash está disponível apenas para pacotes WinGet. [UpdatesPackageScreenProvider.cs:256](../../src/WinProvision.Store/ViewModels/UpdatesPackageScreenProvider.cs#L256) |
| 17 | Coleções e perfis | 72 | Selecione pacotes WinGet ou Microsoft Store sem versão fixa para baixar. [CollectionsViewModel.cs:965](../../src/WinProvision.Store/ViewModels/CollectionsViewModel.cs#L965) |
| 18 | Infraestrutura e componentes compartilhados | 66 | Pode ser necessário reiniciar a sessão para o PATH ser atualizado. [WingetBootstrapper.cs:470](../../src/WinProvision.Core/Services/WingetBootstrapper.cs#L470) |
| 19 | Provisionamento e LAN | 60 | O endereço precisa ser HTTP e apontar para uma rede privada. [LanConnectionCode.cs:53](../../src/WinProvision.Core/Services/LanConnectionCode.cs#L53) |
| 20 | Office | 542 | Produto: {request.Plan.DisplayName}<br>Arquitetura: {request.Architecture} bits<br>Idioma: {request.LanguageId}<br>Canal: {request.ChannelOverride ?? request.Plan.Channel ?? "determinado pela licença"}<br>Aplicativos excluídos: {(request.ExcludedApps.Count == 0 ? "nenhum" : string.Join(", ", request.ExcludedApps))}<br>Produtos adicionais: {(request.AdditionalProducts?.Count &gt; 0 ? string.Join(", ", request.AdditionalProducts.Select(item =&gt; item.DisplayName)) : "nenhum")}<br><br>O Office Click-to-Run poderá fechar aplicativos do Office durante a configuração. [OfficeViewModel.cs:564](../../src/WinProvision.Store/ViewModels/OfficeViewModel.cs#L564) |

## H. Consistência editorial

- A recusa aparece como “elevação recusada” na saída, “Elevação cancelada pelo usuário.” no Office e “A solicitação de elevação [...] foi cancelada.” na fila. A redação alterna diagnóstico, frase direta e explicação contextual. [OperationRunner.cs:883](../../src/WinProvision.Core/Services/OperationRunner.cs#L883) [OfficeDeploymentToolService.cs:1080](../../src/WinProvision.Core/Services/Office/OfficeDeploymentToolService.cs#L1080) [operations.pt-BR.json:117](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L117)
- Operações usa “Remoção agressiva concluída.” e “Force Uninstall concluído.”. “Instalado” aparece sem ponto, enquanto os dois resultados de remoção terminam com ponto. [operations.pt-BR.json:67](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L67) [operations.pt-BR.json:82](../../src/WinProvision.Store/Assets/Localization/operations.pt-BR.json#L82)
- “Escopo incompatível” é rótulo capitalizado no histórico, aparece em minúsculas no meio da saída e abre uma sentença no tradutor. [OperationHistoryEntry.cs:33](../../src/WinProvision.Core/Models/OperationHistoryEntry.cs#L33) [OperationRunner.cs:883](../../src/WinProvision.Core/Services/OperationRunner.cs#L883) [WingetErrorTranslator.cs:187](../../src/WinProvision.Core/Services/WingetErrorTranslator.cs#L187)

## I. Native AOT

- O csproj ativa PublishAot em Release. Native AOT exige trimming e restringe carregamento dinâmico e geração de código em runtime. Para a entrega de textos, isso afeta a disponibilidade de propriedades acessadas por nome e tipos necessários a leitores que dependam de reflexão. [WinProvision.Store.csproj:15](../../src/WinProvision.Store/WinProvision.Store.csproj#L15) [Visão geral do Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
- Há modelos de textos com GeneratedBindableCustomProperty, além de Binding e x:Bind no XAML. Catálogos são abertos como streams de manifesto. A compatibilidade de cada ligação e recurso no binário publicado ficou sem validação em execução. [AppDetailsViewModel.cs:12](../../src/WinProvision.Store/ViewModels/AppDetailsViewModel.cs#L12) [NoticeOption.cs:6](../../src/WinProvision.Store/ViewModels/NoticeOption.cs#L6) [NoticeBar.xaml:21](../../src/WinProvision.Store/Controls/NoticeBar.xaml#L21) [AboutContentCatalog.cs:210](../../src/WinProvision.Store/Services/AboutContentCatalog.cs#L210)

## J. Condições prévias identificadas

- Tradução de falhas, rótulos de histórico e diagnóstico bruto têm pontos de entrada distintos. Texto direto e chave indireta coexistem dentro dos catálogos. Plurais, listas e datas têm contratos próprios em cada fluxo. A auditoria não identificou uma alteração de código comprovadamente indispensável antes de uma migração. [OperationRunner.cs:916](../../src/WinProvision.Core/Services/OperationRunner.cs#L916) [OperationHistoryEntry.cs:33](../../src/WinProvision.Core/Models/OperationHistoryEntry.cs#L33) [about-content.json:6](../../src/WinProvision.Store/Assets/about-content.json#L6) [CloudBackupFileRow.cs:19](../../src/WinProvision.Store/ViewModels/CloudBackupFileRow.cs#L19)

## K. Não verificado

- Alcance de cada candidato C#, variantes condicionadas a flags e textos que escapem aos padrões da varredura. A presença de uma string em fonte não comprova que o usuário consegue vê-la.
- Valores retornados por catálogos e metadados remotos, exceções do sistema, resultados de instaladores e processos externos e registros históricos existentes. O inventário registra expressões e pontos de consumo detectados.
- UI de UAC, seletores nativos, textos dos próprios instaladores, conteúdo integral de documentos de licença abertos separadamente e scripts executados fora da Store.
- Resolução de todas as chaves formadas dinamicamente e reaproveitamento por templates, além da ordenação real dos textos mais longos após inserir valores em runtime.
- Comportamento de um pacote Release publicado, recursos produzidos na compilação e execução com culturas diferentes da padrão.

## Cobertura de arquivos XAML e C#

- **XAML**. 21/21 arquivos com ocorrências detectadas foram lidos. A varredura leu 32 arquivos desse tipo no universo selecionado.
- **CS**. 185/185 arquivos com ocorrências detectadas foram lidos. A varredura leu 446 arquivos desse tipo no universo selecionado.
- **Total**. 206/206 arquivos com ocorrências detectadas. O total real de arquivos XAML e C# com texto visível em execução permanece não verificado.
