# Projeto híbrido: mecânica do RO1 + visual 3D do RO3

## Visão

Jogar Ragnarok com **as regras do RO1 pré-renewal** (servidor rAthena) e **o visual 3D do RO3** (cliente Unity
original, falando com este emulador RO3Emu). O rAthena é a fonte da verdade do jogo; o RO3Emu só traduz o estado
do rAthena para o cliente RO3 desenhar. Uso pessoal, um jogador, em casa.

Meta de curto prazo: **caçar no prt_fild08 com as regras do RO1** (andar, ver os monstros do rAthena, bater com
o dano do RO1, ganhar EXP e drops, usar poções).

## Arquitetura

```
Cliente RO3 (Unity, C:\Games\Ragnarok3)
   │  protocolo RO3 + hooks do cliente (src/Ro3Emu.ClientHooks)
RO3Emu híbrido (este repositório, .NET 10)
   │  src/Ro3Emu.Server/Rathena/*: um "cliente RO1" por jogador
rAthena pré-renewal (C:\Ragnarok\2_Server, PACKETVER 20200401, sem ofuscação)
```

- `Rathena/RathenaProtocol.cs`: leitura/escrita de pacotes RO1; tamanhos em
  `<DataDir>/rathena/packet_lengths_20200401.txt`.
- `Rathena/RathenaLink.cs` (singleton): configuração `Rathena` (Host, LoginPort 6900, Pin, Enabled), checa login no
  rAthena, abre e fecha a conexão de cada conta, converte coordenadas (`ToRo3`/`ToRathena`) usando
  `<DataDir>/rathena/map_calibration.json` (mapa RO1 → `sceneEntry` RO3 + deslocamento).
- `Rathena/RathenaPlayer.cs`: a conexão viva de um jogador (login → char → map, keep-alive `0x0360`, andar
  `0x035F`, troca de mapa `0x0091`).
- `Rathena/HybridSync.cs`: aplica no RO3 os teleportes vindos do rAthena.
- Ganchos no núcleo do RO3Emu: `Http/SdkEndpoints.cs` (login), `Game/Core/RoleSessionService.cs` (entrada e
  andar), `Game/Core/SceneService.cs` (portais do RO3 desligados no híbrido), `Game/Core/SessionRegistry.cs`
  (desconexão), `Game/Character/FunctionService.cs` (funções abertas desde o nível 1).
- Calibração: 1 célula RO1 = 1 metro RO3, sem deslocamento na maioria dos 81 mapas calibrados (Izlude não bate;
  dewata, gl_church, glast_01 têm deslocamento). Ferramentas em `C:\Ragnarok3\ro3-rathena-bridge\Calibration`.

## Já feito (validado)

1. Login e entrada: a conta precisa existir no rAthena; o personagem do RO3 nasce onde o rAthena diz.
2. Andar sincronizado: o andar no 3D move o personagem no rAthena (banco grava a posição).
3. Portais do RO1: sair de Prontera pelo sul leva ao prt_fild08 nos dois lados.
4. Interface estilo RO1 (hooks do cliente): barra de 12 atalhos no topo, arrastável; atributos (Alt+A),
   habilidades (Alt+S) e chat liberados desde o nível 1; chat com espera de 3 s.

## Roteiro proposto (fases)

1. **Monstros e NPCs do rAthena no 3D**: ler os pacotes de unidade (`0x09FE`/`0x09FF`/`0x09FD`, `0x0080`, andar
   de unidades) e criar/mover/remover entidades no RO3; esconder os monstros e NPCs nativos do RO3 nos mapas
   híbridos. Mapear id de monstro RO1 → modelo RO3 parecido.
2. **Combate do RO1**: ataque normal mandado ao rAthena (`0x0437`), dano/HP/morte vindos do rAthena aparecendo no
   3D; morte e renascer do jogador.
3. **Progressão do RO1**: EXP base/classe, nível, HP/SP, atributos com o custo do RO1, sincronizados com a janela
   do RO3.
4. **Itens do RO1**: drops no chão, pegar, inventário, poções (uso de item), peso e zeny.
5. **NPCs do RO1**: Kafra (teleporte/armazém), Curandeira, lojas; diálogo do rAthena mostrado na janela do RO3.
6. **Habilidades do RO1**: usar skills da barra de atalhos com as regras do rAthena.

## Restrições e regras

- A regra "1:1" do `AGENTS.md` vale para o RO3Emu original. **No código híbrido a fonte das regras é o rAthena**:
  documente o pacote RO1 usado (id e campos) em vez do arquivo do cliente RO3.
- O resto do `AGENTS.md` continua valendo: estado só no `GameLoop`, sem estado mutável em `static`, avisos quebram
  a compilação, métodos curtos, mensagens de commit em inglês e **sem linhas de atribuição de ferramenta**.
- Não alterar a instalação original do RO3Emu (`C:\Ragnarok3\RO3Emu-win-x64`) nem a do jogo além do que o
  `ClientTools play` já faz.
- Atributos param em 99 (regra do RO1).
- Configuração do rAthena que o híbrido assume (`conf/import/battle_conf.txt`): `delay_battle_damage: no`. O dano
  normal entra no HP no mesmo instante em que o golpe é mostrado, e não depois da animação de ataque (até 1 s). Isso
  não é oficial, mas o RO3 desenha o número na hora do `0x08C8`, e com o atraso a barra de HP caía até 1 s depois.
  O `damage_walk_delay` continua no valor oficial (0): o golpe só para o personagem na célula
  (`RathenaPlayer.OnSelfHit`).

## Como compilar, rodar e testar

- Servidor: `C:\Ragnarok3\iniciar_servidor_hibrido.bat` (compila em Release e abre com DataDir
  `C:\Ragnarok3\ro3emu-hibrido-data`, portas 5380/20000/33100/5381). Feche o servidor antes de compilar de novo.
- Jogo: `C:\Ragnarok3\jogar_hibrido.bat` (ClientTools `play`, reaplica os hooks).
- Hooks do cliente: `dotnet build src/Ro3Emu.ClientTools/Ro3Emu.ClientTools.csproj -c Release
  -p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed`.
- rAthena: `C:\Ragnarok\2_Server` (login 6900). Contas de teste: `ponte` (PonteRO3), `admin` (PancadaSan, Algoz).
- Teste sem o jogo: `src/Ro3Emu.BotCli` com `BOT_ACCOUNT`/`BOT_PASS`, contra um servidor de teste em outras portas
  (ex.: 5390/20010/33110/5391, compilado com `-o` para outra pasta).
- Log do cliente: `C:\Users\joaoa\AppData\LocalLow\gravity\ro3\Player.log`; diagnóstico pelo GM HTTP
  (`POST /ro3emu/gm?account=admin`, cabeçalho `X-Ro3Emu-Operator` com o token de
  `C:\Ragnarok3\ro3emu-hibrido-data\operator.token`, corpo `!client find X`).
