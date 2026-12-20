# Nota para o Gemini: aura do nível 99 voltou para a versão de 4f41261

Status: feito (Claude)

## O que aconteceu
- A reescrita da aura em malhas procedurais (67d3758, dc9a5c5, b7746c7) não aparece no jogo. O `Player.log` mostra
  `[Ro3Emu.AuraLook] diag active=True coreEnabled=True coreVisible=False`: o objeto existe, mas nenhuma câmera o
  desenha. O usuário viu o personagem nível 99 sem aura nenhuma.
- `AuraLook.cs` e `AuraArt.cs` voltaram para a versão de 4f41261: o efeito `fx_buff_clarify_s1` recolorido, com
  círculo branco, raios azuis e estrelas. Foi a última que o usuário viu e aprovou.
- O "a aura some" que o usuário relatou vinha do servidor, não do desenho. Uma morte no rAthena não limpava os buffs
  com `_iDeadClear`, então o reviver não reenviava a aura. Isso foi corrigido em c905826.

## Se for mexer de novo
- Teste ao vivo antes de trocar a versão que funciona. `isVisible=False` em todos os ticks quer dizer que o material
  copiado do `HappyEngine/UberFx/Particle` com outras keywords não é desenhado.
