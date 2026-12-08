# Night City Item Database: funcionalidades por tela

O que cada tela faz hoje e onde há espaço para crescer, usando os livros como base. Atualizado em 01/12/2026 (v1.13.0 publicada; Night Market na mesa e Hustle prontos para a próxima versão).

As páginas citadas são as **impressas** no *Cyberpunk RED Core Rulebook* v1.25 (CP:R), conferidas no PDF. O índice do próprio livro erra algumas páginas nessa edição: Backup (Lawman), por exemplo, está na p.158 e não na p.153. Os detalhes técnicos de cada tela ficam no [guia técnico](DESENVOLVIMENTO.md).

**Como ler as melhorias:**
- **Prioridade:** Alta = muda a mesa toda semana; Média = enriquece campanhas; Baixa = acabamento ou nicho.
- **Tamanho:** P = dias; M = uma rodada; G = várias rodadas.
- 🧩 marca regras que já estão na ferramenta só como texto ou item e não têm mecânica.

---

## Mapa das telas

| Grupo no menu | Tela | Rota |
|---|---|---|
| Itens | Catálogo | `/catalog/:categoria` |
| Minha coleção | Listas, Favoritos, Comparar | `/lists`, `/favorites`, `/compare` |
| Personagens | Gerenciador e ficha (6 abas) | `/characters`, `/characters/:id/:aba` |
| Ferramentas de mestre | Gerador de Inimigos, Compêndio de NPCs, Friday Night Firefight, Night Market, Arquiteturas de NET | `/enemies`, `/npcs`, `/combat`, `/night-market`, `/net-architecture` |
| Mesa Virtual | Sessões, mesa do mestre, tela do jogador, entrada pelo link geral | `/mesa`, `/mesa/jogar`, `/mesa/j/:token`, `/mesa/j/` |
| Outros | Clima, Regras Rápidas, Tabelas, Artes Marciais, Glossário | `/weather`, `/rules`, `/tables`, `/martial-arts`, `/glossary` |
| (global) | Busca (Ctrl+K), configurações (efeitos, idioma), aviso de atualização | — |

---

## 1. Catálogo (`/catalog`)

**O que faz**
- 1.084 itens de mais de 30 livros e DLCs: 1.074 conferidos nos PDFs (selo CONFERIDO, com fonte e página) e 1 ainda não conferido.
- Abas por categoria: armas, munição, upgrades de arma, armaduras, cyberware (com Fashionware), Netrunning (decks, programas, Black ICE, hardware), veículos, upgrades de veículo, roupas, equipamento e outros.
- Tabela paginada ou grade de cards. Filtros por atributo, com facetas e contagem, que ficam em rascunho até "Aplicar". Operadores avançados. O estado fica na URL, então dá para mandar um filtro como link.
- Ficha do item:
  - arte (imagens da wiki em 223 itens);
  - descrição;
  - munições e upgrades compatíveis;
  - linha da tabela de alcance da classe (CP:R p.173);
  - "Compatível com" nos upgrades de arma;
  - rank de Moto nos veículos.
- Busca global (Ctrl+K) por nome, fabricante e fonte.

**Espaço de melhoria**

| Ideia | Base nos livros | Prior. | Tam. |
|---|---|---|---|
| Comparar o índice oficial com o catálogo para achar itens que faltam | Night Market Index v1.24 (temos a v1.1) | Média | P |
| Botão "Comprar para…" direto no catálogo (escolhe a ficha e cai na loja dela) | Loja da ficha já existe | Média | P |
| Filtro por disponibilidade (Cheap a Super Luxury) e "o Fixer de Rank X consegue?" | Operator e Reach, CP:R p.159–161; categorias de preço p.375 | Média | P |
| Itens da Night City 2045 e da Night City Gang Guide | Livros ainda sem PDF local | Média | G |
| The Sawtooth (veículo do crossover com Car Wars) | Está no Night Market Index, falta no catálogo | Baixa | P |

## 2. Minha coleção (`/lists`, `/favorites`, `/compare`)

**O que faz:** listas com nome e anotações, favoritos com contador no menu, bandeja de comparação lado a lado com os atributos do schema.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| Transformar uma lista em "pedido": comprar a lista inteira para uma ficha ou trazê-la para um Night Market | Loja da ficha e espaços do mestre no mercado | Média | P |
| Exportar ou importar lista (`.json`) para trocar entre mestres | — | Baixa | P |

## 3. Personagens (`/characters`)

### 3.1 Gerenciador
- Criar, abrir, duplicar, excluir, exportar e importar arquivos `.cyberpunk.json`.
- Cada ficha tem um `Uid` que viaja no arquivo: reimportar a mesma ficha pergunta se é para atualizar a existente ou criar uma cópia.
- O retrato é reduzido no navegador antes de subir (o limite é 2 MB).

### 3.2 Criação (aba Criação)
- **Três métodos:**
  - Streetrat: linha da tabela da Role e template de perícias (CP:R p.73–77, 86–87).
  - Edgerunner: 1d10 por STAT e 86 pontos de perícia (p.77, 88).
  - Complete Package: 62 pontos de STAT, 86 de perícia, 2.550 eb mais 800 eb de moda (p.78, 90, 104–105). Tem variantes de campanha.
- **Seis passos** (Identidade, Caminho de Vida, STATs, Perícias, Equipamento, Resumo), com o idioma nativo em destaque e "Rolar o que falta".
- **Loja da criação:** paginada no servidor, com reembolso por linha e "Reembolsar tudo". Pacotes de Role com a Humanity Loss pré-definida (p.98, 103, 117).

### 3.3 Aba Personagem
- **Base da ficha:**
  - STATs efetivos (a base nunca é sobrescrita; o cyberware soma).
  - Habilidade de Role com resumo e página. A distribuição do Combat Awareness (Solo) e das especialidades de Maker (Tech) é feita na ficha.
  - Perícias com LVL/MOD/BASE e busca em PT ou EN.
- **Saúde:**
  - HP e Wound States, Death Save e penalidade (p.186–188).
  - Critical Injuries com Quick Fix e Treatment (p.187–188, 222).
  - **Tratar lesões** no hospital: paga só a maior DV escolhida (p.225).
- **Armadura e armas:**
  - Armadura por local com ablação; armadura de implante.
  - Armas com munição, pentes extras, modos, Autofire e Supressão, conserto, anexos (3 slots, p.95), granadas como munição e armas de cyberware.
  - Dano manual com "Corpo a corpo (½ SP)".
- **Recursos:**
  - LUCK por sessão.
  - Humanidade à mão (pode passar de 0; abaixo de 1 é Cyberpsicose, p.230).
  - Carteira com − e + no saldo e no IP, "Evoluir" (perícias, Rank, multiclasse; p.142, 410) e o último lançamento.
  - **Fazer um Hustle** (side gig, p.381–385): 1d6 na tabela da Role, coluna pelo Rank, valor no saldo.
- **Histórico** de tudo (dinheiro, IP, combate, lesões, edições), com **Desfazer** nos gastos de IP.

### 3.4 Aba Caminho de Vida
- Lifepath geral e um por Role, com as ramificações (p.45–69).
- Amigos, inimigos e amores em cartões.
- Moda e estilo.
- Moradia e Lifestyle com mensalidade, semana de carência e status (p.377–378). Notas.

### 3.5 Aba Equipamento
- Coluna "Equipados" e a grade "Vestindo agora" com 12 lugares (roupas, armadura, olhos, ouvidos, mãos).
- Inventário com estado (equipado, carregado, guardado), venda, descarte e reembolso das compras ainda intactas.
- Upgrades das armas. Vestíveis com Option Slots (Smart Glasses, Battleglove, Smart Ears…).
- Loja completa, com "Num membro de carne" e "Confirmo os requisitos".
- Itens recebidos sem custo (troca, presente, saque).

### 3.6 Aba Veículos
- **Garagem de qualquer personagem:** comprar veículo e upgrade (com regras de compatibilidade), apelido, foto e token próprios, SDP e vidro à prova de balas, armas montadas, oficina e manutenção com falhas (IR5).
- **Nomad:** Moto com escolhas por Rank, veículos da família, um fora por vez abaixo do Rank 10 e conserto da família (p.162). Inclui Nomad Access (Black Chrome, Vehiclemas, IR4).

### 3.7 Aba Cyberware
- Modelo anatômico com as regiões do livro e slots por região.
- Clínica filtrada pela região, com prévia da instalação: peças-base, lado, custo, faixa de Humanity Loss e teto da terapia.
- Instalar, remover (a peça volta ao inventário), substituir e terapia (p.229–230).
- Efeitos do cyberware na ficha e na mesa: os 237 cyberwares do catálogo foram revisados (01/12/2026). Cada um tem efeito de mesa,
  nota no token ou fica como utilidade que dá para "Usar" no chat.
- **Pacotes** (Bioexotics, corpos FBC, Neuroport, Romanova, Skydrivers, Sponsored Cybereye): as peças de dentro contam para efeitos,
  armas, SP de implante e Linear Frame (IR2 p.67–72; IR3 p.96–104).
- Enhanced Antibodies dobra a cura do Descansar (p.362).
- Regras especiais:
  - Popup Weapons (p.365);
  - Skill Chip (p.358);
  - Chipware Sockets (p.359);
  - Linear Frames com requisitos conferidos (p.367; IR5 p.143);
  - Full Body Conversion (IR3 p.93);
  - membro de carne.

### 3.8 A ficha na Mesa Virtual
- É a mesma tela: o popup "Minha ficha" do jogador e o popup de PC do mestre mostram todas as abas acima.
- Perícias clicáveis rolam no chat, com bônus situacionais e LUCK. O Hustle também vai para o chat.
- O jogador baixa a própria ficha.
- A aba "Ficha" do painel do jogador é um resumo (saldo, IP, LUCK, HP, Humanidade, STATs, armadura, lesões com ícones, armas, cyberware, veículos, perícias) com "Abrir a ficha completa".

**Espaço de melhoria da ficha**

| Ideia | Base nos livros | Prior. | Tam. |
|---|---|---|---|
| 🧩 **Maker (Tech):** telas de consertar, fazer upgrade, fabricar e inventar com DV, custo e tempo por especialidade; o item feito entra no inventário | CP:R p.147–149 | Alta | M |
| ✅ Medicine, Teamwork, Backup, Charismatic Impact, Credibility e Operator com mecânica; Interface com Ações de NET e habilidades clicáveis (01/12/2026) | CP:R p.144–162 | — | — |
| Surgery do Medtech tratando lesões no lugar do hospital (teste contra a DV da lesão) e dose à força com o Airhypo como modo de ataque | CP:R p.149–150, 222 | Média | P |
| Pagamento de trabalho negociado pelo Fixer (+20%, dobro em trabalho perigoso) no diálogo de Recompensa | CP:R p.160–161 | Baixa | P |
| **Reputação e Facedowns:** reputação editável que pesa nos Facedowns (COOL + REP + 1d10), com resultado no chat e o efeito no perdedor | CP:R p.193–194 | Alta | P |
| **Drogas de rua:** tomar uma dose aplica efeito primário com duração e o secundário depois, teste de vício e terapia de vício | CP:R p.227–230 | Alta | M |
| **Cyberpsicose de verdade:** efeitos por faixa e o fluxo "virou NPC do mestre" (ficha travada e cópia para o Gerador) | CP:R p.230–232 | Média | P |
| **Trauma Team:** assinatura (Silver/Executive), mensalidade na moradia e chamada com tempo de resposta e cobertura | CP:R p.222–224 | Média | P |
| ✅ Cura natural ("Descansar": BODY por dia, +2 com Antibiotic) e relógio da campanha com efeitos que expiram (01/12/2026) | CP:R p.126, 222–223 | — | — |
| **Quartel-general (No Place Like Home):** ligar as melhorias de QG já catalogadas à ficha ou a um grupo | DLC No Place Like Home | Média | M |
| **Combate de veículos na ficha:** SDP e dano aplicados no combate, motorista no topo da iniciativa | CP:R p.190–192 (fase 2 dos veículos) | Alta | G |
| **Netrunning na ficha:** deck com programas carregados, slots livres, REZ dos programas e as ações de NET (Interface) | CP:R p.195–208 | Alta | G |

## 4. Gerador de Inimigos (`/enemies`)

**O que faz**
- Fichas automáticas, semiautomáticas (com cadeados) ou manuais, todas validadas contra os templates do DGD: Mook, Lieutenant, Mini-Boss, Boss e Hardened (DGD p.150–152; IR5 p.106).
- Oito perfis e 23 gangues que mudam perfil, lar, idioma, apelido, armas e cyberware (Core p.308–309; DGD; Edgerunners Mission Kit).
- Planner de cyberware com peças-base e slots. Orçamentos com "Válido com exceções".
- Salvar, duplicar, imagem própria e enviar ao combate.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| Gerar a partir das **tabelas de encontro** (dia, noite, meia-noite) com o grupo inteiro pronto para o combate | CP:R p.417–424 | Alta | M |
| Gerar o Cyberpsycho e o Netrunner inimigo prontos | Fichas de exemplo CP:R p.414–416 | Média | P |
| Gangues da Night City Gang Guide e NPCs da Everyday People | DLCs sem PDF local | Média | M |
| Tabelas de NPC por Role (dez de cada) para gerar nome e gancho | Single Player Mode (sem PDF) | Baixa | M |

## 5. Compêndio de NPCs (`/npcs`)

**O que faz**
- 404 NPCs nomeados dos livros: ficha (`sheet`) ou perfil.
- Dossiê com resumo próprio em PT e EN, fontes e páginas, regras especiais e imagem própria.
- Adicionar ao combate com a ficha convertida: armadura vs corpo a corpo, tabela de alcance própria e Autofire.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| 🧩 Regras especiais (`specials`) com efeito no combate: munição que abla 2, imunidades, borgware | Fichas dos livros | Média | M |
| Os 99 NPCs da Night City 2045 | Livro sem PDF local | Média | G |
| Relações entre NPCs (quem trabalha para quem) e filtro por organização | Textos de perfil já escritos | Baixa | M |

## 6. Friday Night Firefight (`/combat`)

**O que faz**
- **Iniciativa:** REF + 1d10 com empate, reordenação à mão e iniciativa só de quem chegou (p.168–169).
- **Ataques** (p.170–178): único, mirado (cabeça ×2, mão, perna), Autofire, Supressão, Shotgun Shell, explosivo, arremesso, corpo a corpo (½ SP), Brawling e Martial Arts (golpes e Cut the Bullet).
- **Defesa e críticos:** esquiva com REF 8+ e −1 cumulativo (regra da casa), críticos como passos pendentes, cobertura por material e escudos (p.182–184).
- **Dano** (p.180–181, 186–188): ambiental (fogo, eletricidade, veneno, queda), lesão crítica escolhida à mão, Death Saves, cura.
- **Recursos:** LUCK no ataque e reroll com Sorte reservada.
- **Cyberware em combate:** Kerenzikov, Sandevistan, Targeting Scope, escudos e imunidades, agora também nos NPCs (gerados, salvos e do
  compêndio, lido da linha impressa). Imunes a clarão, barulho, gás lacrimogêneo, gases e fogo; blindagens contra EMP; FBC EMP Coating.
  Ativações com alvo (Flashbulb, Laser Pointer, Gang Jazzler), liga/desliga (DeathTrance, Prehensile Cyberfoot, Kiroshi Optishield),
  Trauma Response Nanomatrix repara a SP, recarga no relógio da campanha (Sandevistan e Berserk 1 h, Nanomatrix 1 dia).
- **Efeito em área:** Flashbang, Teargas, EMP, Microwaver, Sleep, Poison, Biotoxin, gás tóxico e incendiário nos alvos escolhidos; cada um
  testa contra a DV, os imunes pulam, lesões e condições duram 1 minuto (20 rodadas) e somem sozinhas (p.345–346).
- **EMP:** desliga 2 implantes que fazem algo (nunca os blindados) por 1 minuto; o Mestre também desliga e religa à mão.
  Combat Awareness do Solo NPC.
- **Armas:** 218 armas com modos especiais (`weapon-rules.json`): pentes extras, ferrolho, travar, quebrar na falha, descartáveis que vêm carregadas e não recarregam (Faisal's).
- **Fluxo:** desfazer o último ataque, encerrar combate. PCs ligados à ficha; NPCs com snapshot.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| **Combate de veículos:** veículo como combatente (SDP, assentos, MOVE em combate), partida põe o motorista no topo, atropelar e tiro em veículo | CP:R p.190–192 | Alta | G |
| **Netrunning no combate:** o Netrunner na fila com Ações de NET, andares da Arquitetura ligada, Black ICE como combatente da rede | CP:R p.195–218 + tela de Arquiteturas | Alta | G |
| Ataques em área no mapa: gabarito de explosivo e de Supressão pelos tokens, sem o formulário | CP:R p.173–174 | Alta | M |
| Facedown como ação de combate | CP:R p.194 | Média | P |
| Perseguições | Hot Pursuit (DLC sem PDF) e Hope Reborn | Média | G |
| Tabelas tarô de lesões alternativas | Night City Tarot (DLC sem PDF) | Baixa | P |

## 7. Night Market (`/night-market`)

**O que faz**
- **Mercados:** Core e personalizado, os seis booths do Black Chrome (A a F), Midnight with the Upload, Mr. Amaze, Woodchipper's Garage, Hornet's Pharmacy, Mystery Boxes e Toggle's Temple.
- **Gerador:** 1d6 tipos, 1d10 linhas e d100 por faixa (CP:R p.338–339). Uma linha de categoria sorteia um item e abre uma **linha genérica** para trazer outros da mesma categoria. Midnight Market (p.339).
- **Vitrine:** visão CBK de comprador (BC p.6–8) e visão do mestre (golpes, condição, estoque, preço combinado).
- **Pechincha:** acordos por Rank (p.159–161), condição Damaged/Destroyed (IR5 p.5).
- **Eventos:** Door Prize em roleta (BC+), Mystery Boxes (IR4), visitantes.
- **Referência e ferramentas:** Night Market Index com 1.177 linhas. Ferramentas do Fixer: quanto paga por um item, teste de pechincha e Table of Mystery.
- **Na Mesa:** o mestre abre um mercado e os jogadores compram com a ficha.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| ✅ Pechincha do Fixer no mercado da mesa, com os acordos do Rank (01/12/2026) | CP:R p.159–161 | — | — |
| Vender itens da ficha para o Fixer pela mesa (a ferramenta "quanto o Fixer paga" ligada ao inventário) | IR5 p.5; CP:R p.385 | Média | P |
| Veículo comprado no mercado pelo preço do mercado (hoje vai pelo catálogo) | — | Baixa | P |
| Atualizar o índice para a v1.24 | Night Market Index v1.24 (sem PDF local) | Baixa | P |

## 8. Arquiteturas de NET (`/net-architecture`)

**O que faz**
- Gera arquiteturas por dificuldade: 3d6 andares, ramos, Lobby e Boss Floor (CP:R p.210–211).
- Edita andares (rolar, fixar, travar). Demons e Netrunners inimigos (p.212).
- Defesas Active, Emplaced e Environmental (p.213–216).
- Preço e limites (p.217–218; exemplo TLB LTD = 13.500eb), Watchers e Quiet Jack In (Going Quiet p.4–5).
- Diagrama e exportação.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| **Correr a Arquitetura:** progresso andar a andar com Pathfinder, Backdoor e Eye-Dee contra as DVs e o Black ICE atacando | CP:R p.197–206 | Alta | G |
| Ligar a Arquitetura a uma cena da Mesa (o Netrunner do grupo vê os andares revelados) | — | Alta | M |
| Programas e hardware do deck do PC vindos da ficha | CP:R p.201–208 | Média | M |

## 9. Mesa Virtual (`/mesa`)

### 9.1 Mestre
- **Sessões e cenas:** sessões com as próprias cenas, reabrir sessão e copiar cenas.
- **Mapa** (PixiJS): grade, fundo, tokens (PC, NPC salvo, NPC do compêndio, genérico), áreas, barreiras e imagens. Régua, ping, laço e edição em lote.
- **Combate:** começar combate a partir dos tokens. Ataque rápido pelos cartões "Na cena", com efeitos no mapa, sons e dados 3D. Fila de iniciativa com "Auto / Nome / ???" por NPC.
- **Chat e dados:** dados no servidor (Check com crítico, dano com aviso de lesão), visibilidade pública, privada, secreta ou sussurro, e LUCK.
- **Música:** YouTube sincronizado.
- **Gestão:** recompensa de fim de sessão (eb e IP), convites e assentos, link geral e túnel pela internet (Cloudflare).
- **Mercado:** aba Mercado para abrir um Night Market aos jogadores.
- **Fichas:** popup de cada PC com a ficha completa.
- **Cyberware:** no token, imunidades, notas, ativações com alvo, lista de implantes com "Usar" (linha no chat) e "Desligar (EMP)";
  botão "Efeito em área" na aba Combate.

### 9.2 Jogador
- **Entrada:** pelo link do assento ou pelo link geral (escolhe o assento).
- **No mapa:** move o próprio token, põe o próprio token na cena, áreas e imagens próprias.
- **No combate:** ataca no próprio turno, recarrega, troca de modo, destrava, esquiva e Cut the Bullet, decide o crítico, termina o turno. Vê a iniciativa com "???" para quem não enxerga.
- **Painéis:** Personagem (rolagens, armadura, artes marciais, cyberware ativável com alvo, "Usar" qualquer implante no chat, LUCK reservada), Ficha (resumo + ficha completa), Iniciativa, Imagens, Chat e **Mercado** (quando aberto).
- **Ficha:** importar e baixar a própria ficha.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| **Tabela de encontros na mesa:** rolar encontro do dia ou da noite e soltar os tokens prontos | CP:R p.417–424 | Alta | M |
| **Beat Chart da sessão:** roteiro em batidas que o mestre marca ao longo da noite | CP:R p.395–397 | Média | P |
| **Screamsheet:** gerar a "notícia" que abre a missão e mandar no chat | CP:R p.427; gerador do Interface RED (sem tela) | Média | P |
| Clima de Night City na cena (a rolagem do `/weather` aparece para todos) | Night City Weather p.3–5 | Média | P |
| Neblina de guerra e linha de visão no mapa | — (convenção de mesa) | Média | G |
| Veículos como tokens com SDP e assentos | CP:R p.190–192 | Alta | G |
| Mapas e tokens oficiais | Night City Atlas e Megatoken Pack (assets) | Baixa | P |

## 10. Outros (`/weather`, `/rules`, `/tables`, `/martial-arts`, `/glossary`)

**O que faz**
- **Clima:** temperatura, condição, Strange Weather com duração e os últimos 7 dias guardados (Night City Weather p.3–5).
- **Regras Rápidas e Glossário.**
- **Tabelas:** DV por alcance (CP:R p.173), em metros ou tiles de 2 m, e Critical Injuries do corpo e da cabeça (p.187–188).
- **Artes Marciais:** formas e Special Moves, os mesmos da ficha e da mesa.

**Espaço de melhoria**

| Ideia | Base | Prior. | Tam. |
|---|---|---|---|
| Tabelas de Night City: Zonas e Threat Rating, linha do tempo | CP:R p.236 (linha do tempo), p.295 em diante (zonas) | Baixa | M |
| Sistemas do Interface RED sem tela: Date Path, Salvaging, Breaking Your Stuff, Chasing the Rabbit, Achievements, Murder, ELO TCG | Interface RED (itens já no catálogo) | Baixa | M cada |
| Rules FAQ v1.3 conferido com os JSON de regras | DLC (sem PDF local) | Média | P |

---

## Fila sugerida (o que mais muda a mesa primeiro)

1. **Combate de veículos** (CP:R p.190–192). Completa a aba Veículos, que já tem SDP, armas montadas e Moto.
2. **Netrunning jogável:** ficha do deck, correr a Arquitetura e Black ICE na fila (CP:R p.195–218). É o maior buraco de regra do Core.
3. **Maker do Tech** (CP:R p.147–149): as outras habilidades de Role já têm mecânica (01/12/2026).
4. **Encontros em um clique** no Gerador e na Mesa (CP:R p.417–424).
5. **Drogas de rua e vício** (CP:R p.227–230).
6. **Reputação e Facedowns** (CP:R p.193–194).
7. **Ataques em área pelo mapa** (CP:R p.173–174). Os efeitos sem dano (Flashbang, EMP...) já existem como "Efeito em área"; falta o gabarito no mapa e a munição especial aplicar sozinha no ataque.
8. **Trauma Team e cura natural** (CP:R p.222–224).
9. **Venda de itens da ficha para o Fixer pela mesa** (IR5 p.5); a pechincha do Fixer já existe.
10. **Livros que faltam:** conseguir os PDFs da Night City 2045, Night City Gang Guide, Everyday People, Hot Pursuit e Night Market Index v1.24 abre catálogo, NPCs e gangues novos.

Cada item que entrar precisa respeitar a regra da casa: **o que vai para a ficha aparece igual na ficha da Mesa Virtual** (ver "Ficha na Mesa Virtual" no guia técnico).
