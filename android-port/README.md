# Port experimental de Alquimia e Magia para Android

Alvo da validação estática e dos testes de host: Stardew Valley Android 1.6.15.3 build 26177, SMAPI Android 4.3.2.5 (assembly 4.3.2.0), Harmony 2.4.2.0 e SpaceCore 1.28.4. O pacote de teste é entregue separadamente, para uso local. Este diretório contém o patch do Ars Venefici, licenciado sob MIT, e verificações que aceitam os arquivos dos mods e do jogo como entradas locais.

## Alterações

| Mod | Resultado |
| --- | --- |
| Mana Bar API 1.8.0 | Build experimental Release para `net9.0` reconstruído localmente a partir da DLL da versão fornecida. A API pública mantém as assinaturas originais. O clone superficial usa DeepCloner 0.10.4, que acompanha o pacote com sua licença MIT. As consultas tratam argumentos ausentes e as somas de mana respeitam os limites inteiros. As chaves `moonSlime.ManaBar/CurrentMana` e `moonSlime.ManaBar/MaxMana` foram preservadas. |
| Ars Venefici 1.15.0 | Build Release a partir do commit MIT [1717fce](https://github.com/HeyImAmethyst/Ars-Venefici/commit/1717fce15507eb5e078d4649f5998d25fc1f6dbe). O manifesto declara a Mana Bar API como dependência obrigatória. No Android, a barra de toque oferece livro, seleção de feitiço, grupos, altar e mira. O livro usa a entrada de texto do jogo no Android. |
| Alchemy of the Valley 1.0.11 | Mantido o experimental 1. Os 37 arquivos do ZIP original e do RAR são idênticos por caminho e SHA-256. Entre o original e o experimental, só a DLL muda. O diff completo do IL mostra apenas `c` → `__0` no prefixo de `CraftingPage.clickCraftingRecipe`. O primeiro parâmetro do método Android chama-se `itemToTween` e tem o tipo esperado. Também foram conferidos os alvos de inventário e de uso da barra de ferramentas, que já permite acionar a bolsa e a pedra. |
| Forage Crops 1.0.0, Item Extensions 1.16.0 e Parchment 1.15.1 | DLLs e conteúdo originais. Os logs registram as três versões no modpack; isso confirma presença, sem demonstrar todas as funcionalidades. |

A variante anterior da Mana Bar API só alterava `MinimumApiVersion`. No primeiro log o SMAPI exige 4.5.2. No segundo, o manifesto experimental passa pela exigência inicial e o SMAPI responde `no longer compatible`. O Ars registra `No mana bar API???` nos dois. A reconstrução elimina a referência a DeepCloner dentro da DLL do jogo, mas o texto genérico do SMAPI deixa a causa exata da rejeição original em aberto. A consulta ao Nexus foi bloqueada pela rede da instância e a origem oficial da Mana Bar API 1.8.0 não pôde ser confirmada.

## Compilação e verificações

Os builds usaram o SDK .NET 10.0.404 e o alvo `net9.0`, pois os assemblies Android fornecidos referenciam `System.Runtime` 9. A referência de compilação de SpaceCore foi copiada e adaptada localmente de `Stardew Valley` para `StardewValley`. Para Content Patcher, foi compilada uma referência com os contratos oficiais de [2.9.1](https://github.com/Pathoschild/StardewMods/tree/content-patcher/2.9.1). As duas referências de compilação ficam fora do ZIP. No aparelho, o carregamento depende dos assemblies instalados e do resolvedor do launcher.

Para revisar o patch do Ars, use um checkout do commit indicado e rode `git apply --check /caminho/ars-venefici-android.patch`. O build local usa as DLLs do kit, o contrato de Content Patcher e Item Extensions 1.16.0.

- Integridade do ZIP externo, dos oito ZIPs internos e do RAR. Os 21 hashes internos coincidiram.
- Build Release dos dois mods com zero erros. Os builds emitiram avisos de plataforma e de código legado, incluindo nulabilidade.
- Vinte e duas verificações no host, incluindo assinaturas da API, vínculo com o contrato consumido pelo Ars, limites de mana e leitura das chaves persistidas usando um `Farmer` isolado em memória, sem abrir saves. O teste também executa o clone superficial e compara a ligação Harmony e o corpo IL do prefixo de Alchemy.
- O ZIP final foi extraído e auditado. Contém seis grupos, 11 manifestos com UniqueIDs distintos, 56 JSONs válidos com a sintaxe utilizada pelo kit e 80 caminhos literais `FromFile` conferidos. O conteúdo exclui as DLLs de referência e os arquivos `config.json`.

SMAPI Android do kit tem arquitetura ARM64. Na instância Linux x64, a tentativa de carregar todos os tipos da Mana Bar API com esse SMAPI falhou por incompatibilidade de arquitetura. Os resultados de host exercitam apenas os componentes que podem ser carregados nesse processo.

Para repetir as verificações do pacote e do host, passe apenas caminhos locais:

```bash
python3 android-port/verify/audit_packages.py "$MODS_EXTRAIDOS"
dotnet run -c Release --project android-port/verify/Host.csproj -- \
  "$REFERENCIAS_ANDROID" "$MANA_ORIGINAL_DLL" "$MANA_NOVA_DLL" \
  "$ARS_NOVA_DLL" "$ALCHEMY_ORIGINAL_DLL" "$ALCHEMY_EXPERIMENTAL_DLL"
```

## Instalação e teste no aparelho

1. Faça backup do save, das pastas dos seis mods e de suas configurações. Use uma cópia do save para os testes. Retire as versões anteriores da pasta `Mods` para evitar UniqueIDs duplicados. Extraia as seis pastas do ZIP em `Mods` e reaplique suas configurações em separado.
2. Mantenha as versões Android já instaladas de SpaceCore, Content Patcher e Farm Type Manager. Os logs registram Content Patcher 2.9.1 e FTM 1.26.1. O ZIP inclui Parchment, Forage Crops e Item Extensions.
3. Primeiro teste a Mana Bar API com o próprio content pack e suas dependências, sem Ars. Confirme carregamento e HUD. Teste ações e consultas do Content Patcher, alimento que regenera mana e valores que persistem ao salvar e reabrir.
4. Recoloque Ars e seu content pack. Confirme que o SMAPI carrega os dois mods e que o Ars obtém a API. Em um save de teste com magia desbloqueada, toque em **Book**, edite nome e busca, selecione feitiço e grupo, abra **Altar** de frente para ele e use **Aim** seguido de um toque no terreno. Confira mira e cancelamento, consumo e regeneração de mana, XP, afinidades, salvamento e recarga. Teste diferentes escalas de HUD, modos de controle, toques múltiplos e interferência com o movimento. A configuração `EnableTouchControls` permite desativar a barra.
5. No Alchemy, confira a abertura da bolsa e da pedra com o botão de usar ferramenta, criação com materiais na bolsa e criação sem materiais. Confirme a ausência de falhas Harmony e teste colheita, receitas, o livro do Parchment e os itens de Ars. Compare com o mesmo save usando as versões anteriores em caso de regressão.
6. Para reverter, retire o pacote experimental, recoloque as pastas e as configurações de backup e abra a cópia anterior do save.

O carregamento pelo launcher, a aplicação dos patches Harmony, a integração em jogo, a interface por toque e o round-trip de um save real ainda dependem desse teste no Android.
