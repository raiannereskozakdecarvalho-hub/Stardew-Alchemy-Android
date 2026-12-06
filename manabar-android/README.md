# Mana Bar API 1.8.0 Android Experimental.2

Port da Mana Bar API para Stardew Valley Android 1.6.15.3 build 26177, SMAPI Android 4.3.2.5, .NET 9, SpaceCore 1.28.4, Harmony 2.4.2 e Content Patcher 2.9.1. A alteração é exclusiva da Mana Bar API e seu próprio content pack.

## Proveniência e licenças

O commit solicitado, [e821e80](https://github.com/raiannereskozakdecarvalho-hub/StardewValley/tree/e821e8094beff8d3061cf6c3f6429d02c360009d), inclui o ZIP de release registrado em [0c1d050](https://github.com/Pet-Slime/StardewValley/commit/0c1d0504d01744fc1f2d6ce358224066e8d26122). Os 11 arquivos desse ZIP são idênticos aos do pacote original do Nexus 39117 fornecido no kit. A DLL original tem SHA-256 `77d2302d6fd00bc58a413452172e1566c0157c8442edf3b0bd392ba5e0bf7e46`. O build usa o código C# de 0c1d050, o commit que registrou o pacote. Entre esse commit e e821e80, a única alteração nos componentes de compilação analisados foi em `MoonShared/Attributes/Log.cs`.

O repositório-fonte traz o texto da MPL 2.0 com o aviso de Bell M. O valor MIT em `common.targets` é metadado de empacotamento. A instrução de obtenção da fonte e o patch acompanham a DLL modificada. O ZIP também inclui o aviso MIT do DeepCloner. O PR publica o patch e a infraestrutura, enquanto o pacote e as DLLs de referência são mantidos localmente.

## Incompatibilidades e correções

| Evidência | Tratamento |
| --- | --- |
| O primeiro log rejeita a versão mínima 4.5.2. O segundo, com o manifesto rebaixado, informa `no longer compatible` e o Ars informa que a API está ausente. | Recompilação contra SMAPI Android, de assembly 4.3.2.0, e as referências Android reais, com manifesto mínimo 4.3.2. Os logs antigos não isolam a causa exata da segunda rejeição. |
| A DLL original procurava `Force.DeepCloner.DeepClonerExtensions.ShallowCloneTo` no assembly `Stardew Valley`. A DLL Android `StardewValley` não define esse tipo. | `SEdit` mantém a operação original e passa a resolver a biblioteca MIT DeepCloner 0.10.4. O build empacota apenas essa dependência adicional. |
| `common.targets` usa `net6.0`, caminhos Steam no Windows e tarefas de cópia para a instalação do jogo. `spacecore.targets` aponta para a pasta de mods dessa instalação. | Projeto independente `net9.0`, com os mesmos `.projitems` de MoonShared e MoonSharedSpaceCore, caminhos fornecidos ao script e referências externas marcadas `Private=false`. |
| SpaceCore do kit ainda declara a identidade do jogo de desktop, mesmo sendo a referência recuperada do modpack. | Uma cópia temporária adapta a referência de compilação ao nome e à versão da DLL Android real. O script preserva a cópia do kit. O dispositivo continua a usar seu SpaceCore instalado e o carregador Android. |
| As consultas de mana indexavam argumentos antes de verificar a presença. As somas de mana atual e máxima podiam estourar `int`. | A consulta usa acesso seguro a cada argumento. A soma usa `long` e limita o resultado ao intervalo válido. A ação de Content Patcher e a API compartilham a mesma soma de mana máxima. |
| A Mana declarava uma dependência opcional do Ars sem consumir sua API. O Ars do PR #1 declara a Mana como dependência obrigatória. | O manifesto do ZIP remove a aresta opcional inversa para evitar um ciclo. O consumidor continua obtendo a mesma API pelo UniqueID `moonslime.ManaBarAPI`. |

A auditoria verificou os quatro patches Harmony na referência fornecida. `Farmer.updateCommon` contém uma única gravação de 100 ms em `swimTimer` com a sequência esperada. Os três pós-fixos de tooltip em `SpaceCore.Patches.SkillBuffPatcher` correspondem aos nomes, tipos dos parâmetros e tipos de retorno dos alvos existentes. Os helpers compartilhados ainda incluem `Reflection.Emit`. A aceitação desses helpers, a aplicação dos patches e a renderização pelo launcher precisam de teste no aparelho.

## Compilação e verificação

Use Bash, Git, Python 3 e o SDK .NET 10.0.404 do ambiente. As ferramentas de compilação e os testes rodam no host em .NET 10. O mod é compilado em Release para `net9.0`. O script obtém o código do commit fixado em uma pasta temporária, aplica o patch, empacota usando os arquivos do Nexus fornecidos e executa as verificações antes de mover o ZIP e seu hash para o destino.

```bash
./manabar-android/build.sh \
  "$CHECKOUT_STARDEWVALLEY" "$REFERENCIAS_ANDROID" "$ZIP_ORIGINAL_MANA" "$DESTINO"
```

`REFERENCIAS_ANDROID` é a pasta `03-referencias` do kit e `ZIP_ORIGINAL_MANA` é o arquivo da Mana Bar API em `01-originais`. No ambiente já preparado, use a ativação .NET nas instruções de inicialização ou informe o executável por `DOTNET_COMMAND`.

As verificações reutilizam a abordagem do [PR #1](https://github.com/raiannereskozakdecarvalho-hub/Stardew-Alchemy-Android/pull/1). Comparam a API pública com o release e o contrato de SpaceCore consumido pelo Ars, resolvem as referências de membros Android em metadados, conferem as quatro ligações Harmony, executam o transpiler e a regeneração isolada e provam os limites e a leitura e escrita das chaves de mana em um `Farmer` em memória. As consultas e o gatilho foram verificados pelo IL compilado. A verificação do ZIP compara cada arquivo original e preserva integralmente o content pack, as texturas e as traduções.

As 35 verificações passaram e dois builds em diretórios diferentes produziram ZIPs idênticos. A compilação teve zero erros e emitiu avisos do código compartilhado upstream. O SMAPI do kit é ARM64 e o host é Linux x64. O teste no host não executa o carregamento pelo SMAPI, o HUD ou a integração em jogo.

## Instalação, validação e rollback

1. Feche o jogo e faça backup da pasta anterior da Mana Bar API, do seu `config.json` e do save. Use uma cópia do save durante os testes.
2. Verifique o hash fornecido com `sha256sum -c ManaBarAPI-1.8.0-Android-experimental.2.zip.sha256`. Retire as duas pastas antigas da Mana Bar API da pasta `Mods` e extraia o diretório `ManaBarAPI` do ZIP em `Mods`. Reaplique o seu `config.json` no diretório que contém `ManaBarAPI.dll`. Mantenha o SpaceCore e o Content Patcher da instalação Android.
3. No POCO X5, confirme no log o carregamento do mod e do content pack. Confira HUD, tooltip de alimento com mana, regeneração ao nadar, as quatro consultas de estado e gatilhos de mana, com e sem limite superior na consulta de intervalo. Verifique consumo e regeneração, o efeito do descanso e a persistência após salvar e reabrir.
4. Com Ars Venefici habilitado, confirme a obtenção da API, a conjuração, o débito e a recuperação de mana. Teste o HUD com as escalas e os controles por toque usados no aparelho. Compare o log com os erros anteriores.
5. Para reverter, feche o jogo, retire a Mana Bar API experimental, restaure a versão anterior e seu `config.json` e reabra a cópia anterior do save.
