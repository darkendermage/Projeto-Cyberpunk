# Night City Item Database: guia técnico

Documentação para quem vai mexer no código. A apresentação do aplicativo para jogadores está no [README](../README.md), e a lista de funcionalidades por tela, com o que ainda dá para melhorar segundo os livros, em [FUNCIONALIDADES.md](FUNCIONALIDADES.md).

**Atualizado em 01/12/2026** (versão 1.13.0 publicada; Night Market na mesa, Hustle e ajustes de paridade da ficha prontos para a próxima).

### Visão geral em números

| | |
|---|---|
| Backend | 199 arquivos C# (cerca de 27 mil linhas) em 4 projetos, 10 controllers, 6 arquivos de regras JSON (cerca de 6.300 linhas, cada valor com página) |
| Frontend | 276 arquivos TS/TSX (cerca de 33 mil linhas), 25 rotas |
| Testes | 845 no backend (unitários + integração em SQLite com o seed real) e 315 no frontend (vitest) |
| Dados | 1.084 itens no catálogo, 404 NPCs nomeados, 23 gangues, 1.177 linhas do Night Market Index, 218 armas atacando em todos os modos |
| Entregas | 174 commits, releases por tag até a v1.13.0, executável único de cerca de 56 MB com atualização automática |

### Princípios que valem para o projeto inteiro

- **Regra de jogo mora no servidor.** Cada valor dos JSON de regras traz `source` (página conferida no PDF) ou `complementary` (regra da casa ou da aplicação), e um teste recusa valor sem nenhum dos dois. O frontend só mostra o que a API devolve.
- **Estado grande é JSON com versão.** Ficha, combate, cena, mercado e arquitetura são uma linha com uma coluna JSON e `Version`; quem grava com versão velha recebe 409.
- **Ficha da mesa = ficha do app.** Tudo o que existe na aba de personagem (`/characters/{id}`) precisa funcionar igual na ficha da Mesa Virtual: o popup "Minha ficha" do jogador e a ficha que o mestre abre na mesa são o mesmo componente (`EmbeddedCharacter`). Ver "Ficha na Mesa Virtual" em Personagens.
- **Dados canônicos em português.** Interface com `t('pt', 'en')`, dados com `tv()`/`L.D()` e o dicionário `data-en.json`.
- **Livros como base.** Os PDFs ficam em `%USERPROFILE%\Downloads\Cyberpunk PDFs`; tabelas e valores novos saem de lá, com página.

- **Backend:** C# / ASP.NET Core 10 Web API, EF Core 10, FluentValidation
- **Frontend:** React 19 + TypeScript (Vite), TanStack Query, React Router, CSS Modules
- **Banco:** PostgreSQL 16 (principal, com migrations). SQLite como modo local sem instalação.

## Executável para Windows (para enviar a amigos)

```powershell
powershell -ExecutionPolicy Bypass -File deploy\desktop\publicar.ps1
```

O script gera:

- `artifacts\NightCityItemDB.exe` (cerca de 50 MB): um arquivo só, com .NET, frontend, catálogo e configuração embutidos. Não precisa instalar nada.
- `artifacts\NightCityItemDB-win-x64.zip`: o `.exe` mais o `LEIA-ME.txt`, pronto para enviar.
- `artifacts\NightCityItemDB.exe.sha256`: o hash que a atualização automática confere.

Parâmetros opcionais: `-Versao 1.3.0` (padrão `0.0.0-dev`) e `-Repositorio dono/repo` (o repo do GitHub de onde o programa busca atualizações; sem ele, a atualização automática fica desligada). As versões oficiais saem pelo GitHub Actions (abaixo), não deste script rodado à mão.

Como o executável funciona:

- **Ao abrir:** dois cliques abrem uma janela de console e o navegador em `http://localhost:5090` (porta diferente da 5080 usada pela API em desenvolvimento). Clicar de novo com o programa aberto só reabre o navegador.
- **Onde ficam os dados:** num banco SQLite em `%LOCALAPPDATA%\NightCityItemDB\catalogo.db`, fora da pasta do programa. Trocar o `.exe` por uma versão nova mantém favoritos, listas e itens cadastrados.
- **Atualizações:** antes de uma migration, o programa guarda uma cópia do banco (as 3 mais recentes). Quando o catálogo embutido muda, ele é reimportado pelo `slug`, sem tocar em favoritos e listas.
- **Configuração:** a padrão está em `deploy/desktop/appsettings.Desktop.json`. Um `appsettings.Desktop.json` ao lado do `.exe` sobrescreve o padrão (por exemplo, para trocar a porta).
- **Aviso do Windows:** o `.exe` não é assinado, então o SmartScreen pode avisar na primeira execução ("Mais informações" > "Executar assim mesmo").

### Lançar uma versão (atualização automática)

```bash
git tag -a v1.3.0 -m "O que mudou nesta versão"
git push origin v1.3.0
```

O workflow `.github/workflows/release.yml` roda os testes do backend e do frontend, gera o executável com essa versão e cria a Release no GitHub com `NightCityItemDB.exe`, `NightCityItemDB.exe.sha256` e o `.zip`. A mensagem da tag vira as notas da versão. A tag precisa estar no formato `vX.Y.Z`.

Nos executáveis já distribuídos (`Desktop/AppUpdater.cs`):

- Ao abrir, o site consulta `GET /api/app/update`, que lê a última Release do repositório (cache de 1 hora; sem internet, nada aparece).
- Havendo versão maior, aparece um aviso no topo com **Atualizar agora**, as novidades e a opção de esconder até a próxima versão.
- **Atualizar agora** chama `POST /api/app/update`: baixa o `.exe` novo ao lado do atual (`.new`), confere o SHA-256, renomeia o atual para `.old`, põe o novo no lugar e reinicia. A aba aberta espera o programa voltar e recarrega. O `.old` é apagado na abertura seguinte.
- O banco fica em `%LOCALAPPDATA%`, então favoritos, listas e personagens continuam. Se a versão nova tiver migration, o backup automático continua valendo.
- A pasta do `.exe` precisa ser gravável (Downloads, Documentos, Área de Trabalho). Em `Arquivos de Programas`, o aviso explica o que fazer.
- O repositório vem do build (`-p:UpdatesRepository`, que o workflow preenche com o próprio repo). `"Updates": { "Enabled": false }` num `appsettings.Desktop.json` ao lado do `.exe` desliga a checagem.
- Executáveis anteriores a esse recurso não sabem se atualizar: a primeira versão com atualização automática precisa ser enviada à mão.

## Executar localmente (desenvolvimento)

Pré-requisitos: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) e Node.js 26 ou superior (`frontend/.nvmrc`). Para usar o PostgreSQL, você também precisa de Docker ou de um PostgreSQL 14+ instalado.

### 1. Banco de dados

**Opção A: PostgreSQL (recomendado)**

```bash
docker compose up -d          # sobe o Postgres em localhost:5432 (usuário/senha: cyberpunk)
```

Se você já tem um PostgreSQL, crie o banco `cyberpunkdb` e ajuste `ConnectionStrings:Postgres` em `backend/src/CyberpunkDb.Api/appsettings.json`.

**Opção B: SQLite (sem instalar nada)**

Basta rodar a API com `Database__Provider=Sqlite` (passo 2). O arquivo `cyberpunk.db` é criado automaticamente.

### 2. API

```bash
cd backend
dotnet run --project src/CyberpunkDb.Api --launch-profile http
# ou, sem Postgres:
# PowerShell:  $env:Database__Provider="Sqlite"; dotnet run --project src/CyberpunkDb.Api --launch-profile http
# bash:        Database__Provider=Sqlite dotnet run --project src/CyberpunkDb.Api --launch-profile http
```

Na primeira execução, a API aplica as migrations (Postgres) ou cria o schema (SQLite) e importa o catálogo de `data/seed/` quando o banco está vazio.

- API: http://localhost:5080/api
- Swagger: http://localhost:5080/swagger

### 3. Frontend

```bash
cd frontend
npm install
npm run dev
```

Acesse **http://localhost:5173**. O Vite encaminha `/api` para `http://localhost:5080`; para outro endereço, defina `VITE_API_URL`.

Para produção, rode `npm run build` e copie `frontend/dist` para `backend/src/CyberpunkDb.Api/wwwroot`. A API passa a servir o site.

### Testes

```bash
cd backend && dotnet test     # 845 testes: filtros, validação, gerador de NPCs e gangues, Compêndio de NPCs (dados e API), regras de personagem (criação, loja, cyberware, veículos, Hustle, hospital), Night Market, Arquiteturas de NET, Friday Night Firefight (incl. a varredura das 218 armas em todos os modos), Mesa Virtual (porta dos jogadores, assentos, link geral, cenas, combate ao vivo, dados e chat, mercado, recompensa, túnel), atualização automática e integração da API (SQLite + seed real)
cd frontend && npm test       # 315 testes: filtros, URL, editor de NPCs, Compêndio, tabela de alcance, perícias, Lifepath, anatomia do cyberware, veículos, carteira, hospital, Hustle, Night Market, combate e Mesa Virtual (grade, áreas, tokens, mira, dados 3D, ícones de lesão, mercado)
```

## Arquitetura

```
backend/
  src/CyberpunkDb.Domain          entidades e enums (rótulos pt-BR em [Display])
  src/CyberpunkDb.Application     schema das categorias, motor de filtros, serviços, validação
  src/CyberpunkDb.Infrastructure  EF Core (TPT), migrations Postgres, seed
  src/CyberpunkDb.Api             controllers REST, ProblemDetails
  tests/CyberpunkDb.Tests         unitários + integração (WebApplicationFactory)
frontend/src
  api/        cliente tipado + hooks React Query
  lib/        lógica pura de filtros (testada) e formatação
  features/   catalog (abas, cards, lista, filtros, ficha), search, favorites, lists, compare, reference, characters, night-market, net-architecture, combat, table (mesa virtual)
  components/ layout (header com skyline, sidebar), UI base, arte vetorial dos itens
data/
  source/     compêndio original (markdown)
  source/errata/  correções conferidas com os PDFs (um arquivo por livro)
  source/night-market-index.json, black-chrome-booths.json  extraídos dos PDFs (Night Market)
  seed/       catálogo no formato de importação (gerado)
tools/compendium-import/convert.mjs   conversor compêndio -> seed
tools/night-market/extract.mjs       Night Market Index e booths do Black Chrome a partir dos PDFs
```

### Modelo de dados

- **Table-per-type:** `Items` guarda os campos comuns (nome, preço, fabricante, fonte, página, sistema, origem, tags, texto de busca). Cada categoria tem sua tabela com colunas tipadas, como `Weapons` (ROF, dano, pente...), `ArmorItems` e `CyberwareItems`.
- **Relacionamentos:** armas e munições ligadas por calibre (`WeaponCalibers` e `AmmunitionCalibers`), cyberware ligado à sua peça base (`RequiresItemId`), além de fabricantes, livros, favoritos e listas.
- **Campos flexíveis** apenas onde fazem sentido: `ExtraAttributesJson` (`jsonb` no Postgres).
- **Subtipos com atributos próprios:** cada campo declara a quais subtipos se aplica. A API rejeita, por exemplo, SP em roupas, e a interface esconde o filtro correspondente.

### Filtros

Cada categoria declara seus campos uma única vez, em `Application/Catalog/Categories/*Category.cs`, com uma expressão C# tipada (`w => w.Rof`). Dessa declaração saem:

- o predicado SQL de cada operador (`eq`, `neq`, `gt`, `gte`, `lt`, `lte`, `between`, `in`, `nin`, `all`, `isnull`);
- as facetas com contagem (cada uma calculada sem o próprio filtro);
- a ordenação, com valores vazios sempre por último;
- o schema que o frontend usa para montar filtros, cards, ficha, comparação e o formulário de edição.

No painel, as alterações ficam em rascunho até o clique em **Aplicar Filtros**. Atributos numéricos com poucos valores (ROF, dados, alcance) usam seletores de mínimo e máximo preenchidos pelo próprio schema. A chave "Operadores avançados" libera =, ≠, >, < e "sem valor".

O catálogo abre em **tabela** paginada. As colunas de atributos de cada categoria vêm de `TableFields`, e em telas estreitas as colunas Fabricante e Fonte passam para baixo do nome. A **grade** de cards continua disponível.

Critérios de campos diferentes são combinados com **E**. Valores do mesmo campo são combinados com **OU**, ou com **todos** no caso de propriedades. Toda a filtragem, paginação e busca acontece no backend. A URL guarda o estado, então dá para compartilhar um filtro como link.

**Adicionar um atributo** exige três passos: criar a propriedade na entidade, adicionar uma linha `Number(...)`/`Choice(...)` na categoria e gerar uma migration. **Adicionar uma categoria** exige criar a entidade, uma classe `*Category`, registrá-la em `CategoryRegistry` e gerar uma migration.

PostgreSQL e SQLite têm conjuntos de migrations separados, porque os tipos de coluna diferem. Gere os dois:

```bash
cd backend
dotnet tool restore
# PostgreSQL
dotnet ef migrations add NomeDaMudanca --project src/CyberpunkDb.Infrastructure --startup-project src/CyberpunkDb.Api --output-dir Persistence/Migrations
# SQLite (executável desktop)
dotnet ef migrations add NomeDaMudanca --project src/CyberpunkDb.Migrations.Sqlite --startup-project src/CyberpunkDb.Api --output-dir Migrations -- --provider Sqlite
```

## Categorias e tabelas de referência

- **Cyberware** inclui o Fashionware (tipo "Fashionware"), como no Core (p.111): 7 Option Slots sem peça base.
- **Netrunning** reúne Cyberdecks, Programas, Black ICE e Hardware de Cyberdeck, com classe, ATK, DEF, REZ, PER e SPD (Black ICE) e os slots: os que cada item ocupa e, nos decks, os livres, os só de Programa e os só de Hardware (Core p.196–208; Interface RED 3 p.39–42). Agents e Apps continuam em Itens Avulsos.
- **Veículos** têm o rank de Moto do Nomad para entrar no Family Motorpool: Core p.162 e o valor "Nomad Access" de Black Chrome, 12 Days of Vehiclemas e Interface RED 4. Fica vazio quando o livro diz que o veículo não pode ser obtido pelo Moto (bicicleta, JetBoy Hoverboard, Sky Queen).
- **Upgrades de Armas** têm o campo "Compatível com": as classes de arma em que o upgrade cabe, filtráveis e exibidas em grupos (Pistolas, Shoulder Arms...). As condições ("não Exóticas", "só Shoulder Arms") seguem em "Restrições de compatibilidade". A ficha da arma lista as munições e os upgrades compatíveis.
- **Tabelas** traz a tabela de DV por alcance do Core (p.173), tiro único e Autofire, em metros ou em tiles de 2 m (a medida que o próprio livro usa para áreas, p.174), e as tabelas de Critical Injury do corpo e da cabeça (p.187–188). A ficha de cada arma mostra a linha da sua classe.

A troca de categorias tem migration própria (`NetrunningAndMoto`): as linhas de Fashionware e dos itens de netrunning mudam de tabela mantendo o Id, então favoritos, listas e NPCs salvos continuam apontando para eles.

## Gerador de Inimigos

Página `/enemies`. Toda ficha, gerada ou montada à mão, passa pelo mesmo validador (`Application/Npcs/Validation/NpcValidator.cs`), exposto em `POST /api/npcs/validate`. O frontend não contém regras do jogo: ele envia a ficha e mostra o relatório (orçamentos, valores derivados, erros, avisos e fontes).

- **Automático:** escolhe categoria (e Hardened), gangue opcional, perfil opcional, seed opcional e implantes obrigatórios/proibidos. O gerador distribui STATs e perícias pelos pesos do perfil, compra equipamento e cyberware dentro dos orçamentos e valida. Se a ficha não passar, tenta outra seed (até 25 vezes) e, no fim, explica o motivo.
- **Semiautomático:** os valores travados (cadeado), o nome e o conceito são mantidos; o gerador completa o resto com o orçamento que sobra. Escolhas impossíveis (STATs travados acima do orçamento, obrigatório que depende de um proibido, cyberware obrigatório caro demais) são recusadas antes de gerar, com a sugestão de ajuste.
- **Manual:** editor completo com validação ao vivo. Implantes são instalados por `POST /api/npcs/cyberware/install`, que usa o mesmo planner do gerador (adiciona a peça base, aloca slots e pares, recusa proibidos).

### Regras e fontes

Os parâmetros ficam em um único arquivo, `backend/src/CyberpunkDb.Application/Npcs/Rules/npc-rules.json`. Cada valor traz a página conferida no PDF (`source`) ou a marca `complementary` quando é uma regra adotada pela aplicação. Um teste garante que nenhum valor fique sem uma das duas. A página mostra tudo isso em **Fontes e parâmetros**.

| Regra | Fonte |
|---|---|
| Templates Mook/Lieutenant/Mini-Boss/Boss e Hardening (STAT, perícia, HP/SP sugeridos, bases, orçamentos, qualidade de arma, Role) | DGD p.152 |
| Perícias gratuitas (Native Language 4, mais 13 perícias em 2), STAT entre 2 e 8, LUCK fora do orçamento | DGD p.151–152 |
| Skill Base = STAT + nível, com penalidade de armadura | DGD p.7 |
| HP, Seriously Wounded, Death Save | CP:R p.79 |
| Lista de perícias, STAT ligado e custo (x2) | CP:R p.81–85 |
| Preço de armas Poor/Excellent; exóticas só na qualidade padrão | CP:R p.342 |
| Opção ocupa 1 slot quando não indicado; Internal/External/Fashionware com 7 slots; instalação incluída no preço | CP:R p.110–111 |
| Speedware exclusiva; Cyberaudio Suite única; Chipware Socket ocupa 1 slot e recebe 1 chip | CP:R p.112–113 e p.359 |
| Implanted Linear Frame muda HP e Death Save | CP:R p.367 |
| Hardened sem itens Poor Quality, exceto Mooks | IR5 p.106 |

O DGD (p.150) chama os templates de "guidelines, not hard rules". Por isso, violar um orçamento ou máximo é um erro que bloqueia o status **Válido**, mas o Mestre pode aceitá-lo com uma justificativa: a ficha fica **Válida com exceções**. Erros mecânicos (peça base ausente, slots estourados, item inexistente) não aceitam exceção. Faixas sugeridas (HP, SP, bases) geram só avisos. Uma ficha com erros só pode ser salva como **Rascunho**. O status é sempre recalculado no servidor.

Regras complementares (sem valor oficial): o (x2) do Core também conta no orçamento de perícia do DGD; uma armadura por local; capacidade do corpo (dois olhos, dois braços, duas pernas, um Neural Link); probabilidade de Role por categoria; e os oito perfis de inimigo, que orientam o gerador mas não são regras.

### Gangues

A seção `gangs` de `npc-rules.json` traz 23 gangues: as da era RED, de 2045 (Core p.308–309, com o detalhe do Danger Gal Dossier para 6th Street, Bozos, Generation Red, Maelstrom, Piranhas e Tyger Claws), e as da era 2077 do Edgerunners Mission Kit (p.25–27). A gangue é uma camada sobre o perfil (`Generation/GangOverlay.cs`):

- **Perfil e identidade:** com o perfil em "Aleatório", o sorteio fica entre os arquétipos típicos da gangue. O lar sai do território dela, o idioma nativo segue os pesos dela e o apelido vem da lista temática.
- **Equipamento:** a gangue soma pesos aos implantes, itens (roupas Gang Colors, drogas, granadas) e perícias secundárias do perfil, e multiplica os pesos de STAT. As classes de arma preferidas vão para o início da lista, mas só quando o skill da arma do perfil pode usá-las.
- **Cyberware:** a gangue pode trocar a faixa de gasto (Maelstrom 70–100% do orçamento, Generation Red 5–30%), evitar implantes (os Animals não usam cyberware de força nem de combate) ou proibir tudo (Inquisitors). Esses tabus só valem para o que o gerador escolhe sozinho: implantes obrigatórios escolhidos pelo usuário continuam sendo instalados.

Descrição, estética, território e o que os livros dizem que cada gangue carrega têm página. O equipamento vem principalmente das tabelas de encontro do Core (p.418–424) e das fichas de membros do DGD. Os pesos do gerador (`bias`) são interpretação da aplicação e ficam marcados como complementares. Na página, o painel da gangue mostra tudo isso em **Nos livros e no gerador**. A ficha guarda o `gangId` no JSON, sem coluna própria.

**Divergência registrada:** o catálogo marca o Chipware Socket com 0 slot. O validador segue o Core (p.359), via `cyberware.overrides` em `npc-rules.json`.

## Compêndio de NPCs

Páginas `/npcs` e `/npcs/{id}`. Os dados ficam em `data/source/npc-compendium.json`, embutido no assembly `CyberpunkDb.Application` (`Npcs/Compendium/NpcCompendium.cs` carrega e indexa por `id`, como singleton). A API é só leitura: `GET /api/npc-compendium` (lista) e `GET /api/npc-compendium/{id}` (ficha completa; 404 se não existir). Não há tabela nova nem migração. O frontend só mostra o que a API devolve; as regras de combate continuam no servidor.

### Quem entra

Entra quem tem nome próprio e atende a uma destas condições:

- tem ficha no livro (`kind: "sheet"`);
- tem pelo menos um parágrafo próprio sobre a pessoa (`kind: "profile"`).

Não entram: nome citado de passagem, autor de citação ou de artigo fictício, marca ou mascote, ficha genérica (mesmo com apelido de categoria) e PC pré-gerado que o livro não trate como personagem da história. "The Clown" e "Boom-Boom" entram (rótulo de uma pessoa só); "Road Ganger" não (tipo). Um NPC em vários livros é uma entrada só, com todas as fontes; havendo mais de uma ficha, vale a mais recente e `sheetNote` registra a diferença.

Morgan Blackhand, Rogue, Johnny Silverhand e outros são `profile` porque os livros não imprimem ficha para eles. Nada é inventado para preencher essa lacuna.

### Formato do JSON

Uma lista de entradas. Números e nomes de armas, equipamentos e perícias ficam em inglês, como nos livros. Só `summary`, `specials[].text` e `sheetNote` têm `{ "pt", "en" }`, e são escritos por nós (nunca copiados do livro).

```json
{
  "id": "adam-smasher", "name": "Adam Smasher", "aliases": [],
  "kind": "sheet", "role": "Solo", "roleRank": 9, "rep": 10, "affiliation": "Arasaka",
  "sources": [{ "book": "Edgerunners Mission Kit: The Jacket", "page": 38 }],
  "summary": { "pt": "...", "en": "..." }, "sheetNote": null,
  "sheet": {
    "hp": 75, "seriouslyWounded": null, "deathSave": 17,
    "stats": { "INT": 6, "REF": 8, "...": 0, "EMP": null },
    "armoredStats": {},
    "weapons": [{ "name": "...", "skill": "Heavy Weapons", "attackBase": 18, "damage": "2d6", "rof": 1, "magazine": 80,
                  "class": "MachineGun", "autofireMultiplier": 5, "autofireOnly": true, "rangeDv": [22, 20, 17, 20, 25, null, null, null],
                  "melee": false, "notes": "..." }],
    "armor": [{ "location": "Body", "name": "...", "sp": 18, "spVsMelee": 18 }],
    "skills": { "Evasion": 0 }, "armoredSkills": { "Athletics": 0 },
    "gear": [], "cyberware": [],
    "specials": [{ "name": "...", "text": { "pt": "...", "en": "..." } }]
  }
}
```

(Os `0` acima são só ilustração; o teste de dados recusa página 0.)

- `id` é o slug único do nome. `kind` é `sheet` ou `profile`; em `profile`, `sheet` é `null` e `role`, `roleRank` e `rep` são opcionais. `sources` tem ao menos uma entrada, com o livro e a **página impressa** (a do rodapé, não a do PDF).
- `stats`, `skills` e `attackBase` guardam o valor impresso, sem recalcular. `—` no livro vira `null`.
- `armoredStats` guarda os valores entre parênteses de `REF 8(6)`, os que já trazem a penalidade da armadura; fica vazio quando o livro não os imprime. `armoredSkills` faz o mesmo para perícias como `Athletics 13 (11)`. O combate usa esses valores quando existem.
- `rangeDv` (opcional, em `weapons`) tem oito valores, das faixas 0-6 a 401-800 m/yds, copiados da tabela que a ficha imprime para a arma, com `null` nas faixas `—`. Quando existe, o combate usa essa tabela no lugar da tabela geral de alcance, nos ataques normais e em Autofire.
- `autofireMultiplier`: arma "Autofire only" imprime "See Type" no DMG. Fica então `damage` com o dano de Autofire (`2d6`), `autofireMultiplier` com o multiplicador impresso (`x5` vira `5`) e `notes` registrando o "See Type". As classes `Smg`, `HeavySmg` e `AssaultRifle` levam o multiplicador da tabela do Core (CP:R p.171 e p.173), que as fichas não imprimem: `3`, `3` e `4`.
- `autofireOnly` (opcional, em `weapons`): `true` quando o livro imprime "Autofire only". A mesa abre a arma em Autofire e esconde ataque normal e tiro mirado.
- `spVsMelee` (opcional, em `armor`) é a coluna "SP vs Melee/Charged Tech Weapons". Vale a metade do SP arredondada para cima ou o SP inteiro; um teste de dados recusa outro valor.
- `class` é um valor de `WeaponClass` quando a arma do livro corresponde a um; `null` em armas fora da tabela (punhos do Smasher), e então `melee` diz como a arma se comporta.

### Combate

`POST /api/encounters/{id}/combatants` aceita `compendiumNpcId`. `FighterViews.Compendium` monta o `CombatSnapshot`: STATs de `armoredStats` quando existem, HP e BODY da ficha, SP de corpo e cabeça de `armor`, perícias traduzidas para as chaves de `NpcRuleBook.Skills` (as que não batem ficam fora do snapshot, mas continuam na ficha), cada arma como `CombatWeapon` e `Cyberarm` quando há um Cyberarm no cyberware. `spVsMelee` igual ao SP inteiro liga `FullSpVsMeleeBody` ou `FullSpVsMeleeHead`, e então o corpo a corpo não reduz aquele SP, nem depois da ablação. Armas da perícia Brawling ficam com `HalvesArmor` falso (CP:R p.176), a não ser que `notes` imprima "Halves SP"; nas demais o campo fica `null` e segue `melee`. O combatente é do tipo `Npc`. Adicionar um `profile` devolve erro de validação ("Este NPC não tem ficha oficial") e um `id` desconhecido devolve 404.

**O que o combate não faz sozinho:** as regras especiais (`specials`) são só texto na ficha. Habilidades de Role, de corpo borg ou de equipamento (a munição do Smasher, que tira 2 de SP por acerto, por exemplo) não alteram os cálculos; o Mestre as aplica.

### Extração e conferência

Os scripts ficam em `tools/npc-compendium/` e precisam do `pdftotext` (xpdf ou poppler) no PATH. A pasta padrão dos PDFs é `%USERPROFILE%\Downloads\Cyberpunk PDFs`; outra pasta pode ir como argumento.

```bash
node tools/npc-compendium/extract.mjs ["pasta dos PDFs"]   # acha todo bloco de ficha; gera out/blocks.json e out/report.txt
node tools/npc-compendium/reconcile.mjs                    # todo bloco precisa de destino; sai com 1 se algum sumiu
node tools/npc-compendium/check-wording.mjs ["pasta dos PDFs"]  # sai com 1 se um texto nosso repete 8+ palavras seguidas de um livro
```

- **`extract.mjs`** acha os blocos pela linha de STATs e escreve um rascunho (cabeçalho, STATs, texto bruto, página impressa) mais um relatório por livro. Ele não publica nada: o JSON final é conferido ficha a ficha contra o PDF e as biografias são escritas à mão. `out/` é gerado e não vai para o git.
- **`reconcile.mjs`** compara os blocos com as entradas do JSON (mesmo livro e página, nome compatível) e com `discarded.txt`. Bloco sem destino é erro, para nenhuma ficha sumir em silêncio.
- **`discarded.txt`** lista o que foi encontrado e não entrou, uma linha por bloco: `<livro> | p.<página> | <nome> | <motivo>` (genérico, sem nome próprio, texto de passagem...). Linhas com `#` são comentários. Se um bloco novo aparecer, ele entra no JSON ou ganha uma linha aqui com o motivo.
- **`check-wording.mjs`** garante que `summary` (EN), `specials[].text` (EN) e `sheetNote` (em inglês) são palavras nossas.

### Como corrigir um NPC

1. Abra o PDF na página impressa citada em `sources` e confira o valor errado.
2. Edite a entrada em `data/source/npc-compendium.json`. Mantenha o valor impresso (`—` vira `null`) e o mesmo `id`, para não quebrar links. Textos próprios ficam em PT e EN.
3. Se mudou texto, rode `check-wording.mjs`. Se mexeu em fontes ou descartes, rode `reconcile.mjs`.
4. `cd backend && dotnet test`: o teste de dados confere formato, páginas, IDs únicos, os dois idiomas e as regras acima. O arquivo é um recurso embutido, então o backend precisa ser recompilado.

## Personagens

Páginas `/characters` (gerenciador) e `/characters/{id}/{aba}`. Cada personagem é uma linha própria no banco, com a ficha em JSON (`Characters.SheetJson`), o histórico em `CharacterEvents` e o retrato em `CharacterPortraits`. Trocar de personagem nunca mistura dados: o editor de cada ficha é recriado ao trocar.

### Criação

| Método | STATs | Perícias | Equipamento |
|---|---|---|---|
| **Streetrat** | uma linha inteira da tabela da Role, 1d10 ou escolhida (p.73–77) | template fixo da Role (p.86–87) | pacote da Role (p.98, 103, 117) + 500 eb |
| **Edgerunner** | 1d10 por STAT, cada um na sua coluna (p.77); aceita dados físicos digitados | 86 pontos nas 20 perícias da Role, de 2 a 6 (p.88) | pacote da Role + 500 eb |
| **Complete Package** | 62 pontos, 2 a 8 (p.78); variantes de 50 a 80 pontos | 86 pontos, máx. 6, 13 básicas ≥ 2 (p.90) | 2.550 eb gerais + 800 eb só de moda (p.104–105) |

O idioma de origem entra no nível 4 sem custo (p.45); Streetslang não conta como idioma de origem. Perícias (x2) custam o dobro. A conclusão é recusada enquanto houver erro bloqueante; ao concluir, o Streetrat e o Edgerunner recebem o pacote da Role com a Humanity Loss pré-definida, e o Complete Package guarda a sobra do orçamento geral e perde a de moda. Variantes de campanha (ex.: Major Hero) ficam gravadas no personagem e aparecem marcadas como variante.

### Abas

- **Personagem:** STATs efetivos (base nunca é sobrescrita; cyberware como Grafted Muscle and Bone Lace e os Implanted Linear Frames já entram no valor), Habilidade de Role clicável com o resumo das regras, perícias com LVL/MOD/BASE e busca em português ou inglês, HP e Wound States, Death Save e sua penalidade (só avança por ação explícita), Critical Injuries com Quick Fix e Treatment, armaduras com ablação, armas com munição, Autofire/Supressão e anexos, LUCK, modificadores temporários, progressão por IP e histórico. A carteira tem − e + no saldo e no IP, "Evoluir" (perícias, Rank, multiclasse), o último lançamento e **Fazer um Hustle** (abaixo). O painel de lesões tem **Tratar lesões** (hospital) e o dano manual tem "Corpo a corpo (½ SP)". Gastos de IP em perícia e Rank são desfeitos pelo Histórico ("Desfazer", só no passo mais recente de cada perícia ou Role).
- **Caminho de Vida:** tabelas do Lifepath geral e um Lifepath por Role do personagem (com as ramificações do livro), relações (amigos, inimigos, aliados, amores, contatos), moda e estilo, moradia e lifestyle com pagamento mensal e status calculado.
- **Veículos:** garagem de qualquer personagem (comprar veículo e upgrade, apelido, foto e token próprios, dano em SDP e vidro, armas montadas, oficina e manutenção do IR5). Para o Nomad, o Moto (CP:R p.162): escolhas por Rank, veículos da família, um fora por vez abaixo do Rank 10, conserto da família. Regras em `vehicle-rules.json`.
- **Equipamento:** saldo e lançamentos, loja, itens recebidos sem custo (troca entre jogadores, presente, saque; só depois da criação), inventário com estado (equipado, carregado, guardado; armadura na cabeça ou no corpo), venda e descarte, upgrades das armas e os vestíveis com Option Slots. Disparar, recarregar e a ablação de armadura continuam na aba Personagem.
- **Cyberware:** na clínica, "Onde instalar" põe uma Option direto num vestível do inventário (Smart Glasses, Battleglove, Smart Ears...) sem precisar de Cybereye ou Cyberarm; o painel "Vestíveis com slots" (aba Equipamento) mostra slots, a mão da luva e o que ela cobre. Busca e categoria empilhadas na clínica, modelo anatômico em SVG com as regiões do livro, slots por região, clínica filtrada pela região, prévia da instalação (peças-base incluídas, lado, custo, faixa de Humanity Loss, teto da terapia), remoção, substituição e terapia.

### Exportar e importar

Cada personagem pode ser exportado para um arquivo `.cyberpunk.json` (botão de download no cartão do gerenciador ou no cabeçalho da ficha) e importado em outro computador ou banco pelo botão **Importar** do gerenciador. O arquivo leva a ficha, o histórico e o retrato; valores calculados não vão, o servidor recalcula ao importar. Cada ficha tem um `Uid` que viaja no arquivo: importar um arquivo de uma ficha que já existe pergunta se é para **atualizar a existente** (mesmo Id, histórico local mantido) ou **criar uma cópia**; um Uid desconhecido cria um personagem novo (com "(importado)" no nome se já houver um igual). Na Mesa, o jogador importa a própria ficha pelo painel e ela atualiza a cópia do mestre sem perguntar. Os itens são reencontrados pelo identificador do catálogo (`slug`), não pelo número interno, e os que o catálogo de destino não tiver ficam de fora com aviso, junto com o cyberware instalado neles. Um arquivo editado à mão entra com as pendências apontadas pela validação. O formato tem versão (`formatVersion`): um aplicativo antigo recusa arquivos de uma versão mais nova.

### Criação, loja e efeitos

- A criação tem seis passos: Identidade, **Caminho de Vida** (como no livro, logo depois da Role, CP:R p.43), STATs, Perícias, Equipamento e Resumo. O botão **Rolar o que falta** (também na aba Caminho de Vida) rola só as tabelas em branco: origem cultural, tabelas gerais e de estilo, amigos/amores/inimigos (uma vez só, mesmo que o resultado seja zero) e o fluxograma da Role seguindo as ramificações; perguntas de escolha ficam para o jogador. O Lifepath é opcional e não impede a conclusão.
- A loja (criação e "Adicionar itens") é paginada no servidor (12 por página por padrão) e alcança o catálogo inteiro; clicar no nome mostra a descrição do item. Os cabeçalhos Item, Categoria e Preço ordenam o catálogo inteiro antes de paginar (`sort=Name|Category|Price&desc=true`). A clínica de cyberware pagina e ordena no cliente (`sorting.ts`), sem rolagem própria; as tabelas de compras e de inventário também ordenam por coluna.
- **Reembolso** (`purchase/undo`): durante a criação, qualquer compra volta inteira (botão por linha e "Reembolsar tudo"). Depois da criação, só o que foi pago com o saldo e ainda está como comprado: armadura sem ablação, arma descarregada, munição completa. Cyberware devolve o dinheiro e a Humanity Loss aplicada. Compras com o orçamento da criação, já fechado, são vendidas ou descartadas.
- O formulário de novo personagem e o passo Identidade destacam o **idioma nativo** enquanto ele falta: a origem cultural só sugere as línguas, e a pendência diz que só falta o idioma.
- Os efeitos de cyberware ficam em `cyberwareEffects` no JSON de regras: bônus de STAT com teto e acúmulo, bônus de perícia (somados à BASE quando valem sempre, só anotados quando dependem da situação, como "+2 em testes que envolvem visão") e efeitos de jogo exibidos no painel "Efeitos do cyberware". Um teste confere que cada efeito cita página e aponta para um item existente no catálogo.

Atalhos: Ctrl+S salva na hora; Alt+1 a Alt+5 trocam de aba (Personagem, Caminho de Vida, Equipamento, Veículos e Cyberware). Campos de texto salvam sozinhos em fila; ações de regra são comandos no servidor. Toda gravação leva a versão da ficha: se outra janela salvou antes, a API responde 409 em vez de sobrescrever.

### Regras que entraram nas rodadas 7 a 9

- **Cyberware na mesa:** efeitos com tipo (`cyberwareEffects`): iniciativa (Kerenzikov, Sandevistan), tiro mirado e longo alcance (Targeting Scope, TeleOptics), imunidades a lesões, piso de STAT, escudos, ativação por botão com linha no chat.
- **Popup Melee/Ranged Weapon** guardam uma arma de uma mão do inventário (CP:R p.365). **Armas de cyberware** viram linhas de arma na ficha.
- **Armadura de implante por local** (Subdermal, Skinweave...), ablada separada na cabeça e no corpo.
- **Skill Chip** feito para uma perícia, com preço por (x2) (CP:R p.358). **Chipware Sockets** repetíveis num Neural Link (CP:R p.359).
- **Granadas e foguetes como munição** (CP:R p.345), recarregando lançadores.
- **Armas descartáveis** (`noReload` no `weapon-rules.json`): Faisal's Convenience e OnlyChance (Toggle's Temple p.5 e p.8) saem da loja com o pente cheio de Basic Ammo e não recarregam na ficha, no combate nem na mesa; a ficha mostra "Descartável" no lugar do botão.
- **Membro de carne:** Wolvers e outras opções de mão e pé vão num braço ou perna de carne (clínica e loja). **Implanted Linear Frame** confere BODY (com cyberware, sem o frame) e o número de Grafted Muscle (CP:R p.367; IR5 p.143).
- **Hospital** (CP:R p.225): paga-se só a maior DV escolhida (DV10 50eb · 13 100eb · 15 500eb · 17+ 1.000eb) e todas as lesões com DV de Treatment igual ou menor saem tratadas; opção sem custo para o Medtech da equipe.
- **The Hustle** (CP:R p.381–385, "side gigs"): com 7 dias livres o personagem rola 1d6 na tabela da Role e o Rank da Role Ability escolhe a coluna (1–4, 5–7, 8–10). As 10 tabelas estão em `economy.hustle`. O app rola ou aceita o dado da mesa; multiclasse escolhe a Role; o valor vai para o saldo e o histórico. No popup da mesa, o resultado também vai para o chat.
- **Artes marciais:** formas e Special Moves em `martial-arts-rules.json`, usados na criação (lista fechada), na página `/martial-arts` e nos ataques da mesa.
- **Sorte reservada** (regra da casa): reservar 1 LUCK com a rolagem deixa o reroll do chat de graça.

### Habilidades de Role e relógio da campanha

As sete Roles que eram só texto ganharam mecânica (CP:R p.144–162). As tabelas ficam em `roleAbilities` no `character-rules.json`, o estado de cada Role em `RoleData` da ficha e as regras em `Characters/Roles/`. Os testes de Role vencem a DV (empate falha); o app rola com crítico ou aceita o dado da mesa; no popup da mesa o resultado vai ao chat.

| Role | O que faz na ficha | Fonte |
|---|---|---|
| Rockerboy | Fãs (pessoa, grupo, multidão) conquistados com Rank + 1d10 contra DV 8/10/12, favores com o que cabe no Rank, LUCK; favor que falha fica bloqueado por uma semana | CP:R p.144–145 |
| Media | Boatos passivos que o mestre rola em segredo (DV 7/9/11/13) e entrega à ficha; busca ativa; publicar matéria com credibilidade por Rank e bônus de provas, sem LUCK, sem repetir tema | CP:R p.151–153 |
| Exec | Terno, moradia corporativa sem aluguel, Trauma Team por Rank; aba **Equipe** com Team Members do livro (função, linha de STAT, pacote), Loyalty com a tabela de ganhos e perdas, Loyalty Save, fim de sessão (−1 sem ganho, teto 10, abaixo de 0 sai), reposição pelo RH (200eb) e entrada no combate | CP:R p.153–157 |
| Lawman | Tabela de reforços por Rank; "Chamar reforço" no turno do jogador (d10 ≤ Rank, 1d6 rodadas, 6 traz o nível acima) e os reforços entram sozinhos no combate | CP:R p.158–159 |
| Fixer | Contatos, Reach, Haggle e Grease por Rank; culturas e idiomas no nível 4; pechincha no mercado da mesa com os acordos do Rank; organizar Night Market uma vez por mês (Midnight no Rank 9) | CP:R p.159–161 |
| Medtech | Especialidades de Medicine (Surgery dá 2 níveis por ponto; Medical Tech = Pharmaceuticals + Cryosystem); fármacos conhecidos, síntese (DV13, 200eb, doses = Medical Tech), dose em si ou num personagem da mesa com o efeito do livro (Speedheal, Stim, Antibiotic, Surge, Rapidetox); benefícios do Cryosystem | CP:R p.149–150 |
| Netrunner | Ações de NET por turno e as Interface Abilities clicáveis (rolam na mesa); deck e programas do inventário | CP:R p.147 |

- **Relógio da campanha:** segundos desde o início da campanha, guardados com as configurações da mesa. O mestre avança na Mesa (+1 rodada, minuto, hora, 8 horas, dia, semana) e cada rodada nova do combate anda 3 segundos (CP:R p.126). Quando o relógio passa do fim de um efeito (Stim por 1 hora, Antibiotic por 7 dias), ele sai da ficha com uma linha no histórico; os "uma vez por dia" esperam pelo relógio. Na ficha, o painel **Efeitos e descanso** mostra um relógio que esvazia para cada efeito, e "Descansar" aplica a cura natural (BODY por dia, +2 com Antibiotic, CP:R p.222–223).
- **Ainda sem mecânica:** as ações do Maker do Tech (consertar, melhorar, fabricar, inventar) e a corrida de Netrunning numa Arquitetura.

### Cyberware na mesa

Os 237 cyberwares do catálogo foram revisados um a um (levantamento em `docs/superpowers/specs/2026-12-01-cyberware-mesa.md`). Todo efeito
vem do `character-rules.json` (`cyberwareEffects`, `cyberware.bundles`) e do `combat-rules.json` (`areaEffects`), sempre com a página.

| O quê | Como funciona | Fonte |
|---|---|---|
| Pacotes | Bioexotics, corpos FBC, Neuroport, Romanova, Skydrivers e Sponsored Cybereye abrem nas peças: BigKatt dá Wolvers, Sandevistan, Reflex Co-Processor e 2× Grafted Muscle; a SP do pacote é a da melhor peça; o Linear Frame de dentro conta para o BODY | IR2 p.67–72; IR3 p.96–104 |
| NPCs | Gerados, salvos e do compêndio levam o cyberware para o combate (o do compêndio é lido da linha impressa) e ganham Kerenzikov, Pain Editor, Reflex Co-Processor, Cyberskull, imunidades e ativações | CP:R p.359–367 |
| Imunidades | Anti-Dazzle e Kiroshi Optishield (clarão), Level Damper (barulho), dois Cybereyes ou Monovision (gás lacrimogêneo, que exige olhos de carne), Nasal Filters (gases), FBC Brimstone Coating (fogo: não toma dano de fogo nem pega fogo) | CP:R p.360–363; IR3 p.86, p.106 |
| Efeito em área | Flashbang, Teargas, EMP, Microwaver, Sleep, Poison, Biotoxin, gás tóxico e incendiário: cada alvo rola STAT + perícia + 1d10 contra a DV; lesões sem o dano bônus e condições duram 1 minuto (20 rodadas) e saem sozinhas | CP:R p.345–346, p.348 |
| EMP | Desliga 2 implantes que fazem algo, nunca os blindados (Hardened Casing, Shield, Shielding, Borgware Hardened); a FBC EMP Coating gasta uma camada no lugar; o Mestre desliga e religa à mão | CP:R p.345, p.367; BC p.17–20; IR3 p.106 |
| Ativações | Flashbulb, Laser Pointer e Gang Jazzler pedem o alvo; DeathTrance (−4 nas Ações) e Prehensile Cyberfoot (−4 de MOVE) ficam ligados até desligar; Trauma Response Nanomatrix devolve a SP; recarga pelo relógio: Sandevistan e Berserk 1 hora, Nanomatrix 1 dia | BC p.18–25; IR3 p.85–108; CP:R p.359; EMK p.34 |
| Utilidades | Lanterna, isqueiro, câmera, agentes, rádio...: "Usar" manda uma linha no chat com o efeito; os de movimento e sentidos aparecem como nota no token | vários |

- Popup Net Launcher (rede, 25 m) e Wirecutter Cyberfingers viraram armas; Enhanced Antibodies dobra a cura do Descansar (CP:R p.362).
- **Regra complementar:** as blindagens contra EMP protegem o tipo de peça inteiro (olho, interno, membro, Borgware); o livro fala de um olho, um membro ou uma peça de Borgware.
- **Ainda sem automação:** munição especial no próprio ataque (o Mestre usa "Efeito em área"), Netrunning (slots de deck, Self-ICE, Ex-Disk) e drogas de rua (AutoInjector, Airhypo).

### Ficha na Mesa Virtual (paridade)

A regra do projeto: **tudo o que se desenvolve na aba de personagem precisa aparecer e funcionar na ficha da Mesa Virtual.**

- **Mesmo componente:** o popup "Minha ficha" do jogador (`MySheetDialog`) e a ficha de um PC que o mestre abre na mesa usam `EmbeddedCharacter`, a mesma tela de `/characters/{id}`, com as mesmas abas (Criação, Personagem, Caminho de Vida, Equipamento, Veículos, Cyberware). Uma função nova na ficha aparece no popup sem código extra.
- **O que muda no popup:** perícias clicáveis rolam no chat (`SheetRollContext`), o Hustle manda o resultado ao chat (`ToTable`), não há troca de personagem nem link para a página da ficha, e o download vira "Baixar minha ficha".
- **Porta dos jogadores:** o popup chama a API de personagens com a chave do assento. `SeatCharacterAccess` libera só o personagem do assento (leitura, comandos e export, nunca duplicar, excluir ou listar), mais `rules`, `store` e `items/{id}`. Uma função nova que chame **outra** rota (mídia, mesa, catálogo) precisa de caminho próprio para o jogador. Exemplos já tratados: a foto e o token do veículo sobem por `POST /api/table/play/media` quando há assento (a rota do mestre é fechada na porta dos jogadores), e concluir a criação no popup troca de aba em vez de navegar para `/characters`.
- **Aba "Ficha" do painel do jogador** (`PlayerSheetPanel`): resumo de leitura rápida (saldo, IP, LUCK, HP, Humanidade, STATs, armadura, lesões com ícones, armas, cyberware, veículos, equipamento, perícias) com o botão **Abrir a ficha completa**, que abre o popup.
- **Checklist de uma função nova na ficha:** funciona no popup do jogador (porta 5081, com assento)? Funciona no popup do mestre? Se mexe no chat ou na mesa, manda o evento certo (`PartyAsync`/broadcast)? Se aparece no resumo do jogador, `PlayerCharacters.Sheet` foi atualizado? Há teste de integração na porta dos jogadores quando a rota é nova?

### Regras e fontes

As regras ficam em `backend/src/CyberpunkDb.Application/Characters/Rules/character-rules.json`, no mesmo formato do Gerador de Inimigos: cada valor tem a página (`source`) ou a marca `complementary`, e um teste garante isso. Perícias, STATs e as regras estruturais de cyberware vêm de `npc-rules.json`, compartilhado.

| Regra | Fonte |
|---|---|
| Métodos de criação, orçamentos, tabelas de STAT e perícias das 10 Roles | CP:R p.73–90 |
| Pacotes iniciais das Roles e Humanity Loss pré-definida | CP:R p.98, 103, 117 |
| Lifepath geral e por Role | CP:R p.45–69 |
| HP, Seriously/Mortally Wounded, Death Save, Critical Injuries, Quick Fix e Treatment | CP:R p.79, 186–188, 222 |
| Humanidade, EMP efetiva e terapia | CP:R p.80, 229–230 |
| Armadura (maior SP, penalidade uma vez, ablação), Autofire, Supressão, 3 Attachment Slots | CP:R p.95, 173–174, 184–186 |
| HL fixa na criação e rolada depois; membro de carne; coberturas e Hardened Shielding | CP:R p.110–116 |
| Full Body Conversion: 0 HL e sem redução do teto nas peças listadas, slots dobrados | Interface RED 3 p.93 |
| Vestíveis com Option Slots: Smart Glasses (2 Cybereye, par conta como um), Smart Lens (1, sem par), Battleglove (3 de braço), Smart Gloves MechaMan/CyberDude/Dynalar, Smart Ears (2 Cyberaudio), capacete MechaMan; a luva desliga as Options do braço por baixo | CP:R p.347, 354; DGD p.148; BC p.37; IR4 p.67; IR5 p.99–100 |
| Lifestyle, moradia e semana de carência | CP:R p.377–378 |
| Custos de IP e multiclasse | CP:R p.142, 410 |
| Efeitos de cyberware na ficha (STAT, perícias, efeitos de jogo) | CP:R p.358–367 (`cyberwareEffects`) |
| Resumo das Habilidades de Role | CP:R p.144–162 |
| Moto do Nomad, veículos da família e upgrades | CP:R p.162; Black Chrome; 12 Days of Vehiclemas; IR4; IR5 (`vehicle-rules.json`) |
| Popup Weapons, Skill Chip, Chipware Socket, Linear Frame | CP:R p.358–367; IR5 p.143 |
| Tratamento no hospital | CP:R p.225 |
| The Hustle (10 tabelas por Role) | CP:R p.381–385 |

Divergências registradas:

- **Seriously Wounded:** o livro diz "menos que" metade do HP. A comparação é configurável (`comparison` no JSON) para quem quiser "igual ou abaixo".
- **Wolvers e Tool Hand:** o catálogo liga essas opções ao Cyberarm, mas o Core permite instalá-las como única peça num membro de carne. Os pacotes de Solo, Tech e Nomad usam isso.
- **Revenda:** o Core não fixa preço de revenda (p.385). O valor combinado na mesa entra como lançamento manual.

Regras complementares (sem valor oficial): Options em vestíveis não custam Humanity (os livros não dizem; a Tetra do DGD, p.59, leva "Battleglove w/ Tool Hand" em GEAR com cyberware "None"; ajustável em `wearableHumanityLoss`), uma cobertura por membro, peças removidas voltam ao inventário, dois braços e duas pernas de carne, e um Lifepath por Role no multiclasse (o Core só o roda na criação, p.53, e não o menciona no multiclasse, p.143: o da criação é mantido e o da Role nova é opcional).

### Extensões preparadas

- **Módulos de Role:** a interface `IRoleModule` (`Characters/Roles/RoleModules.cs`) recebe os dados próprios de cada Role em `RoleData` e entra na validação. Nenhum módulo é obrigatório.
- **Moradia:** o pagamento mensal é registrado por ação; cobrança automática e consequências de inadimplência ficam para depois. O status já é calculado com a semana de carência.
- **QG** (HQ IP, instalações): o catálogo já tem as melhorias de QG; a ficha ainda não as vincula.

## Night Market

Página `/night-market` (em **Outros**) e `/night-market/{id}`. Cada mercado é uma linha própria no banco (`NightMarkets.StateJson`): booths, listagens, vendas e histórico. As compras feitas nesta página são avulsas: vão para o livro do mercado e não mexem nas fichas. Na **Mesa Virtual**, o mestre pode abrir um mercado para os jogadores, e aí a compra do jogador entra na ficha dele (ver "Night Market na mesa"). Como nas outras áreas, o frontend não tem regra de jogo; preços com condição e Haggle são calculados no servidor a cada leitura e compra. Toda gravação leva a versão do mercado (409 se outra janela salvou antes).

- **Mercados:** escolha um mercado pronto, ajuste organizador, Operator Rank, tipos de mercadoria (rolados, sugeridos pelo livro ou escolhidos), linhas por tipo (dados físicos), livros do acervo, seed, chance de itens Damaged e golpe, e gere. A mesma seed monta o mesmo mercado; **Rolar de novo** troca a seed e mantém o livro de vendas.
- **CBK:** o app do Black Chrome (p.6–8): abas por categoria, busca, mapa de booths `@A1`..., cards com foto, fabricante, preço, sales pitch, **Buy Now!!!** e "Pick-up or Browse at Booth". A **Visão do Mestre** mostra golpes, origem de cada listagem, avisos e as ferramentas de edição (condição, estoque, booth, preço combinado, remover, adicionar do catálogo, do índice ou nome e preço).
- **Haggle:** COOL + Trading + Operator Rank + 1d10 dos dois lados, com críticos e empate para o Defensor; os dados podem ser digitados. Vencendo, um acordo do Rank ou abaixo.
- **Linhas por categoria:** uma linha do d100 que nomeia uma categoria ("Armor of 100eb or less") sorteia **um** item dela, e não a categoria inteira (antes um mercado de cyberware passava de 100 itens). Com "Linhas genéricas" ligado (padrão), a linha também abre um espaço genérico para o mestre trazer qualquer item daquela categoria, quantos quiser.
- **Eventos:** espaços "à escolha do Mestre" (escolher ou sortear), Midnight Market, contador de visitantes, Door Prize da Molly (roleta) e Mystery Boxes do Mr. Amaze.
- **Night Market Index:** as 1.177 linhas do índice (v1.1, jan. 2025), com filtro por seção, categoria de preço e "com ficha"/"só no índice"; 954 abrem a ficha do catálogo.
- **Ferramentas do Fixer:** quanto um Fixer paga por um item (condição, se o vendedor avisa, fica quieto ou disfarça, e Haggle de quem vende), teste de Haggle e a Table of Mystery avulsa (Mystery Box ganha com Achievement).

| Mercado | Organizador | Fonte |
|---|---|---|
| Night Market (Core) e Personalizado | Fixer de Operator 5+ | CP:R p.337–339 |
| A 3-Piece's Joint · B Woodchipper's Block Party · C Molly Anderson's Market · D Mister K's Midnight Market · E Ms. Mynah's · F Rex Royale's Casino | Operator 5, 5, 6, 9, 6 e 8 | BC p.131–155 (Molly também BC+ p.2–6) |
| Midnight With the Upload · Must Have Cyberware Deals (Mr. Amaze) · Woodchipper's Garage | The Upload · Mr. Amaze · Woodchipper (Nomad) | IR3 p.25–30, 37–50 |
| Hornet's Pharmacy · Mystery Boxes | Hornet · Mr. Amaze | IR4 p.3–8, 23–28 |
| Toggle's Temple (arsenal: armas só emprestadas, entrada 20eb) | Toggle | IR5 p.35–60 |

### Regras e fontes

Os parâmetros ficam em `backend/src/CyberpunkDb.Application/NightMarkets/Rules/night-market-rules.json`, no mesmo formato das outras regras (página em `source` ou marca `complementary`, conferido por teste). A aba **Fontes e parâmetros** mostra tudo.

| Regra | Fonte |
|---|---|
| Gerador: 1d6 duas vezes sem repetir, 1d10 linhas por tipo, d100 em 20 faixas sem repetir; todas as qualidades presentes; Option traz a peça Foundational; cyberware instalado pelo ripper do vendedor, Fashionware no local | CP:R p.338–339 |
| Midnight Market: 1d10+5 itens raros, Fixer de Rank 9 | CP:R p.161, 339 |
| Reach, Night Market a partir do Rank 5, Haggle e acordos por Rank | CP:R p.159–161 |
| Empate fica com o Defensor; críticos (10 soma, 1 subtrai) | CP:R p.129–130 |
| Oito categorias de preço; sem Fixer, só até Premium | CP:R p.385 |
| Preço Poor/Excellent das armas | CP:R p.342 (`npc-rules.json`) |
| CBK, booths `@#`, Buy Now!!!, taxa por listagem | BC p.6–8 |
| Damaged 1 categoria abaixo, Destroyed 2, Operator 4+ percebe o dano, poucos compram Damaged de 20eb ou menos | IR5 p.5 |
| Mystery Boxes: troca por Achievement, Table of Mystery 1d10 × 1d6 | IR4 p.24, 27–28 |
| Door Prize: bônus de Smash e máscara, exemplo das mil balas de Junk Ammunition | BC+ p.2–3 |
| Categoria de disponibilidade diferente do preço | IR2 p.66; IR5 p.37 |

Divergências registradas:

- **Very Heavy Melee Weapon:** a tabela do gerador diz 100eb (Premium); a de armas (CP:R p.340) e o catálogo dizem 500eb. Vale o catálogo.
- **Itens que o catálogo não tem:** comidas e bebidas da tabela, Bows & Crossbows genérico, Radiation Suit e Shovel or Axe entram com nome e preço da tabela.
- **Black Chrome+ no catálogo:** o slug de "Black Chrome+" vira `black-chrome` na importação, então os 12 itens do BC+ aparecem com a fonte "Black Chrome". O estoque da Molly usa os slugs dos itens para não depender disso.

Regras complementares (sem valor oficial): a roleta do Door Prize (o BC+ só narra o sorteio) e o prêmio a cada 50 visitantes; o sorteio de ajuda das escolhas do Mestre e do Midnight Market (Luxury ou mais, ou arma exótica); itens de outros livros por tipo sorteado; a chance de itens Damaged na segunda mão; piso em Cheap ao descer de categoria; porcentagens arredondadas para baixo; e o estoque, que só é controlado quando o Mestre informa (o Core lista tipos, não o estoque).

### Dados extraídos dos PDFs

`node tools/night-market/extract.mjs ["pasta dos PDFs"]` (precisa do `pdftotext` no PATH) gera `data/source/night-market-index.json` (o índice, ligado ao catálogo pelo nome) e `data/source/black-chrome-booths.json` (os booths de cada listagem do Black Chrome). As poucas linhas que o layout do PDF quebra estão corrigidas à mão no próprio script, cada uma com a página. Os dois arquivos vão embutidos na aplicação.

## Friday Night Firefight (Mesa de Combate)

Página `/combat`, chamada de Friday Night Firefight no menu. As regras do Friday Night Firefight ficam em `backend/src/CyberpunkDb.Application/Encounters/Rules/combat-rules.json`, com página ou a marca `complementary`. Autofire, Critical Injuries, Wound States e Death Save não são repetidos: vêm de `character-rules.json`, as mesmas regras do painel de combate da ficha.

- **PCs** entram como um link para a ficha. Dano (`DamageRequest`, com `HalveArmor` para corpo a corpo), Critical Injuries, Death Saves, cura e munição (`FireRequest`) passam pelas operações da própria ficha.
- **NPCs e genéricos** entram como um *snapshot* (STATs efetivos, bases de perícia, armas do catálogo, SP, HP e BODY) e o estado de cada um (HP, SP ablada, lesões, penalidade do Death Save, munição) fica no encontro. A conta do dano (`Characters/Operations/DamageMath.cs`) é a mesma da ficha.
- **`AttackResolver`** decide acerto, DV, dano e crítico; o `EncounterService` aplica na ficha ou no encontro, passando antes pela cobertura.

| Regra | Fonte |
|---|---|
| Iniciativa REF + 1d10, empate rola de novo; 1 Move Action + 1 Action | CP:R p.168–169 |
| Tiro mirado (−8; cabeça ×2, mão, perna) | CP:R p.170 |
| Ataque à distância contra a DV do alcance ou a esquiva (REF 8+); empate do defensor | CP:R p.172–173 |
| Autofire (2d6 × margem até o multiplicador), Shotgun Shell, explosivos, Suppressive Fire | CP:R p.173–174 |
| Corpo a corpo contra DEX + Evasion; metade do SP; Brawling e Martial Arts pelo BODY | CP:R p.175–178 |
| Fogo, eletrocussão, veneno, queda (sem Critical Injury) | CP:R p.180–181 |
| Cobertura por material e espessura; exemplos; escudos | CP:R p.182–184 |
| Dano, ablação, Wound States, Critical Injuries, Death Save | CP:R p.186–188 |

Também entram no combate: LUCK gasta no ataque (devolvida no desfazer), esquiva com −1 cumulativo por tentativa que zera no turno do próprio personagem (regra da casa), Cut the Bullet e golpes de artes marciais, escudo que absorve como cobertura, armas de cyberware dos NPCs, lesão crítica escolhida à mão, Combat Awareness do Solo NPC (o mestre distribui os pontos; Precision Attack entra em toda arma), iniciativa só dos que chegaram e "Encerrar combate".

Os exemplos do livro são testes: o tiro e o Autofire do Royal (p.170 e p.173), o machete contra o Rico Rico (p.175) e a barricada da Gina (p.182).

Regras complementares: alcance informado em metros; reordenar a fila à mão (`POST combatants/{id}/move`) faz o combatente assumir a iniciativa do vizinho de baixo (ou de cima, no fim da fila) e decide o empate na ordem escolhida, e um empate já decidido não é rolado de novo quando outra iniciativa muda; inimigo genérico com valores iniciais editáveis; munição dos NPCs contada no encontro, de pente cheio ao entrar. A tabela de exemplos de cobertura usa o HP que o livro lista (a porta de metal aparece com 20 HP, embora Thin Steel valha 25 na tabela de materiais).

## Mesa Virtual

Duas páginas:

- `/mesa`: a do mestre, dentro do app.
- `/mesa/j/:token`: a do jogador, renderizada **fora** do `AppShell`. A porta dos jogadores só responde à mesa, e o shell chamaria favoritos, atualização e busca.
- `/mesa/j/`: a entrada do link geral (`LobbyPage`). O endereço do túnel sozinho cai aqui.

### Rede

O Kestrel escuta em duas portas:

| Porta | Configuração | Desktop | Dev |
|---|---|---|---|
| Mestre | a primeira de `Urls` | 5090 | 5080 |
| Jogadores | `Table:PlayerPort` | 5091 | 5081 |

O `Api/Table/PlayerSurfaceGuard.cs` decide pela porta local, não pelo IP, porque o túnel chega de 127.0.0.1.

- **Porta dos jogadores:** só passam `/api/table/play/**`, `GET /api/table/media/{id}`, `/hubs/table` e os arquivos do SPA. O resto responde 404.
- **Porta do mestre:** `/api/table/**` e `/hubs/**` recusam `Origin` de outro site com 403, porque WebSocket não passa por CORS.

### Internet

`Api/Desktop/TunnelService.cs` roda `cloudflared tunnel --url http://localhost:{PlayerPort}` (Quick Tunnel, sem conta) e lê o endereço `*.trycloudflare.com` na saída do processo. O processo morre com o app.

O executável é procurado nesta ordem:

1. o caminho em `Table:Cloudflared`;
2. a pasta `Table:ToolsDir` (padrão `%LOCALAPPDATA%\NightCityItemDB\tools`);
3. o PATH.

O botão do painel baixa o release oficial do GitHub da Cloudflare e confere o cabeçalho `MZ` do arquivo.

### Assentos

`TableSeat` guarda um token aleatório de 128 bits. O jogador o envia no cabeçalho `X-Seat`, ou em `?seat=` nas imagens, que carregam sem cabeçalho. No hub, ele vai como `access_token`. Revogar um assento derruba as conexões dele (`TablePresence`).

### Link geral

`Application/Table/TableLobby.cs` guarda **na memória** se a entrada está aberta e quais assentos alguém já pegou. Ao reiniciar o app, tudo fica livre e a entrada começa fechada. É o que se quer, porque o endereço do túnel muda e a chave guardada no celular (`localStorage`, `ncdb.table.seat`) não vale no endereço novo.

- `GET /api/table/play/lobby`: os assentos livres (rótulo, cor, nome e retrato do PC, nunca a chave). Com a entrada fechada, responde `open: false` e lista vazia.
- `POST /api/table/play/lobby/{id}/claim`: troca a chave do assento, derruba quem tinha a antiga e devolve a nova. A trava do `TableLobby` garante um só vencedor; o segundo recebe 409.
- Entrar com uma chave válida (link individual) também marca o assento como pego.
- Mestre: `GET`/`PUT /api/table/lobby` abre e fecha a entrada; `POST /api/table/seats/{id}/release` troca a chave e devolve o assento à entrada.
- O hub manda `seats` ao mestre quando um assento é pego, liberado, conecta ou desconecta.

### Tempo real

O hub fica em `Api/Hubs/TableHub.cs`, com os grupos `gm`, `players` e `seat:{id}`.

- **Do cliente para o hub:** só a prévia de arraste (`DragToken`, cerca de 20 por segundo) e o `Ping`. Tudo que dura passa pela API HTTP.
- **Do servidor para os clientes:** `scene`, `sceneRemoved`, `encounter`, `encounterRemoved`, `message`, `tokenDrag`, `ping`, `imageDrag`, `party` (uma ficha mudou), `music`, `chatReset` (sessão nova ou reaberta), `market` (o mercado da mesa abriu, fechou ou vendeu) e `seats` (só ao mestre).

Cada assento recebe a própria visão:

- **Cena:** `SceneViews.ForSeat` tira os tokens ocultos e marca `Controllable`. O jogador move os tokens do seu personagem ou de que é dono, desde que não estejam travados, e mexe só nas áreas que ele mesmo pôs.
- **Combate:** `IEncounterObserver` é chamado no fim de toda mutação do `EncounterService`. `EncounterBroadcast` manda o detalhe completo ao mestre. Se o combate é o da cena ao vivo, manda também a visão de cada assento, montada por `PlayerEncounters.For`:
  - do próprio personagem, todos os números, armas e Death Save;
  - dos outros PCs, HP e SP (o grupo vê o grupo);
  - dos NPCs, só o Wound State e os ícones de lesão;
  - a fila mostra **todos** os combatentes; quem o jogador não vê (token oculto ou inimigo sem token) aparece como "???", e o mestre escolhe por NPC: Auto, Nome ou ??? (`queue-name`);
  - o log fica só com o mestre.
- **Chat:** `ChatService` decide quem lê cada linha. Pública vai a todos; privada, ao autor e ao mestre; secreta, só ao mestre (o autor vê que rolou, mas não o resultado); sussurro, ao autor, ao alvo e ao mestre.

### Sessões, recompensa e mercado

- **Sessões:** cada sessão tem as próprias cenas. Começar uma sessão nova fecha as cenas da anterior e limpa o chat; "Reabrir para editar" volta a uma sessão passada; cenas podem ser copiadas para a sessão atual.
- **Recompensa:** no fim da sessão, o mestre dá o mesmo eb e IP a vários personagens com um motivo (`POST /api/table/reward`); entra no histórico de cada ficha e no chat.
- **Música:** YouTube sincronizado para todos, com repetir, volume e recentes.
- **Night Market na mesa:** a aba **Mercado** do mestre escolhe um mercado gerado e o abre para os jogadores (`PUT /api/table/market`, guardado em `TableSettings`). O jogador vê as bancas na aba **Mercado** (só os itens à venda e em estoque; dano escondido aparece como Normal) e compra com o saldo da própria ficha (`POST /api/table/play/market/buy`): a venda vai para o livro do mercado com o handle do personagem e o item entra na ficha pelo preço pedido (`PurchaseRequest.UnitPrice`). Se a ficha recusar (sem dinheiro, calibre), a venda é desfeita. Pechincha continua com o mestre na página do mercado. Veículos ainda cobram o preço do catálogo.

### Cena

O estado fica em `Scene.StateJson` (`SceneState`):

- **Grade:** célula e deslocamento em pixels do mapa, mais os metros por célula.
- **Fundo:** a imagem do mapa e o tamanho dela.
- **Tokens:** canto superior esquerdo e tamanho em células, giro em graus.
- **Áreas:** origem em células, tamanho em metros.

Um token pode representar **um** PC (`CharacterId`), NPC salvo (`NpcId`) ou NPC do compêndio (`CompendiumNpcId`). A imagem segue esta ordem (`SceneViews.ImageSource`): imagem posta no token, retrato do PC, imagem do NPC salvo, imagem do NPC do compêndio, iniciais. A URL leva a data da imagem (`?v=`), e trocar a imagem de um NPC reenvia as cenas que têm tokens dele. O servidor só confere se o NPC existe quando o vínculo muda, para que um token de NPC excluído continue editável. "Criar tokens dos combatentes" copia a origem do snapshot (`CombatSnapshot.NpcId` e `CompendiumId`).

O jogador põe o próprio token com `POST /api/table/play/my-token` (só na cena ao vivo, um por assento: o do personagem do assento, ou, sem personagem, o token de que o assento é dono). Se o personagem está no combate vinculado, o token já nasce ligado ao combatente.

`POST /api/table/scenes/{id}/fight` (`TableFightService`) cria um combate a partir de tokens escolhidos, cada um com seu lado: PC pela ficha, NPC salvo, NPC do compêndio com ficha, e o resto como genérico com o nome do token. Depois vincula a cena ao combate e cada token ao combatente. Se algo falha no meio, o combate é apagado.

Editar a cena usa `Version`; uma versão velha recebe 409. Tokens e áreas são *last-write-wins*, serializados por cena (`SceneLocks`). Só uma cena por vez tem `Active`.

### Imagens de NPC

`NpcPortrait` (por `NpcId`, apagada junto com o NPC) e `CompendiumPortrait` (pelo id do compêndio) guardam os bytes no banco, como o retrato dos PCs, com as mesmas regras (`CharacterService.RequirePortraitFile`: PNG, JPEG, WebP ou GIF, até 2 MB). Rotas: `/api/npcs/{id}/portrait` e `/api/npc-compendium/{id}/portrait`, e `.../portraits` devolve a data de cada imagem para as miniaturas. Duplicar um NPC copia a imagem.

### Mídia

`MediaAsset` fica no banco e os bytes em `Media:Root` (padrão `%LOCALAPPDATA%\NightCityItemDB\media`). O tipo é lido dos primeiros bytes do arquivo. O limite é 15 MB, e o arquivo é servido com cache imutável. O navegador reduz a imagem antes de enviar (`prepareImage` com `MAP_LIMITS`, em `lib/portrait.ts`).

### Ataque rápido

Os cartões "Na cena", embaixo do mapa, mostram as armas de quem pode atirar. O jogador vê as do próprio personagem e só atira no turno dele. O mestre vê as de todos os combatentes e atira com qualquer um, em qualquer turno.

- **Fluxo:** clicar na arma abre a barra de mira (`AimBar`). O alvo é escolhido clicando no token do mapa ou no cartão, e "Disparar" envia. Esc cancela. A lógica pura fica em `aim.ts`, e o estado em `useQuickAttack.ts`.
- **Rotas:** `POST /api/table/play/attack` (jogador) e `POST /api/table/scenes/{id}/attack` (mestre), em `TableAttackService`. As duas chamam o `EncounterService.AttackAsync`, e o servidor rola tudo.
- **Distância:** é medida entre os tokens como na régua (`TableAttacks.Meters`, a mesma regra do `gridDistance`).
- **Ataques em área:** supressão e explosivos precisam de gabarito e ficam no formulário da mesa de combate.
- **Chat:** todo ataque do combate da cena ao vivo, feito por onde for, vira uma linha `Attack` (`ChatService.PostAttackAsync`, chamado pelo `EncounterBroadcast`). O ataque fica em `RollJson`. Os jogadores leem acerto ou erro em todos os alvos, mas dano, DV e defesa só nos PCs (`TableAttacks.ForSeat`).
- **Desfazer:** cada ataque guarda em `EncounterState.Undo` o combate de antes e as fichas dos PCs envolvidos (munição, dano, ferimentos). `POST /api/encounters/{id}/undo-attack` devolve tudo enquanto nada mais mudou: o combate tem que estar na versão que o ataque deixou, e cada ficha também. Qualquer outra ação no combate apaga o desfazer. A linha do chat fica riscada (`MarkAttackUndoneAsync`).
- **Numeração:** `EncounterState.AttackSeq` numera os ataques. `AttackResult.Seq` é o número que a mesa usa para os efeitos e os dados.

### Efeitos no mapa

Cada linha `Attack` nova que chega pelo hub vira um efeito no mapa de quem está vendo a cena do combate (`useAttackFx.ts`).

- **Cálculo:** `board/effects.ts` decide, em lógica pura, o tipo de efeito (tiro, rajada para autofire e shotgun, golpe, explosão), de onde sai e onde cai cada traçante. Também decide o texto que sobe em cada alvo: o HP perdido ou só "ACERTO" e "ERROU", com a mesma regra do cartão do chat. Um atirador sem token na tela (NPC oculto) não desenha nada.
- **Desenho:** `BoardController.showAttack` anima no Pixi o clarão, os traçantes, as faíscas e o texto. Sem movimento (interruptor de efeitos do app ou movimento reduzido do sistema), mostra só um clarão e o texto. O elemento do mapa conta os efeitos em `data-effects`, usado pelos testes.
- **Som:** `sound.ts` sintetiza os sons com Web Audio, sem arquivos. O botão de som da barra do mapa vale para cada pessoa (`tablePrefs.ts`, `localStorage` `ncdb.table.fx`).

### Dados 3D

Toda rolagem e todo ataque novo que chega pelo hub caem como dados 3D sobre o mapa (`features/table/dice3d`). Eles terminam virados para o valor que o servidor sorteou; a animação não decide nada.

- **O que rola:** `dice.ts` (`throwOf`) monta os dados de cada linha como o leitor a vê: os d6 e d10 da fórmula, o d10 extra do crítico, o d10 e os dados de dano de um ataque. Linha secreta vista pelo autor, fórmula sem d6 nem d10, ou dano de NPC escondido do jogador não jogam nada.
- **Geometria:** `faces.ts` tem o d6 e o d10 (trapezoedro pentagonal com as faces planas; as faces opostas somam 11) e a rotação que deixa a face do valor para cima e o número de pé na tela (`faceUpright`). Tudo isso tem teste.
- **Cena:** `diceScene.ts` (three.js 0.186.1) desenha os dados num canvas transparente sobre o mapa. Os números são texturas de canvas na fonte e nas cores do app. O arremesso é animado sem física. Esse módulo só carrega na primeira rolagem, num chunk separado.
- **Bandeja:** `DiceTray.tsx` enfileira as rolagens (no máximo três esperando), mostra o total quando os dados param e toca o som se ele estiver ligado. Sem WebGL, fica só o chat. O elemento conta as rolagens em `data-dice`.
- **Preferência:** cada pessoa liga ou desliga os dados 3D na barra do mapa (`tablePrefs.ts`).

### Dados

`Application/Table/Dice/TableDice.cs` aceita fórmulas com termos `NdS` e constantes ligados por `+` e `-`, até 100 dados. Há três modos:

- `Plain`: soma simples.
- `Check`: um único d10. O 10 natural soma mais 1d10; o 1 natural subtrai 1d10; o dado extra não encadeia (CP:R p.130).
- `Damage`: dois 6 nos d6 avisam de Ferimento Crítico (CP:R p.187).

Sorte: `RollRequest.Luck` gasta pontos do LUCK Pool do personagem do assento só em `Check` (+1 cada, CP:R p.130), pelo `CharacterService.SpendLuckAsync`. O reroll (`POST /api/table/play/rolls/{id}/reroll`, regra da casa) custa 1 LUCK, rola o d10 de novo mantendo a Sorte já gasta e marca `RerollOf`; cada linha só é rerrolada uma vez. As tabelas da mesa vêm de `GET /api/table/rules` e `/api/table/play/rules` (`TableRulesService`).

### Frontend

- `features/table/board/BoardController.ts` desenha com PixiJS (WebGL) de forma imperativa: camadas de fundo, grade, áreas, tokens e sobreposição, mais pan, zoom, arraste, régua, ferramenta de área e ping. Gestos (`board/gestures.ts`): o botão direito faz pan; o esquerdo seleciona, arrasta a seleção inteira ou desenha um laço no vazio; segurar parado 500 ms é ping; no toque, um dedo no vazio faz pan e dois fazem pinça. Mover, apagar, ocultar ou mostrar vários de uma vez vai num só `POST /api/table/scenes/{id}/batch` (jogador: `/api/table/play/batch`, com as regras de posse). As imagens carregam por `<img>`, porque as URLs de mídia não têm extensão.
- A lógica pura fica em `grid.ts`, `templates.ts`, `tokens.ts`, `sources.ts` (de onde vem o token), `lobby.ts` (chave guardada no aparelho), `fight.ts` (combate a partir dos tokens) e `panels.ts` (largura dos painéis), com testes.
- `useTableHub.ts` cuida do SignalR e da reconexão; os eventos atualizam o cache do React Query.
- Os painéis laterais têm largura ajustável (`panels.ts`, `PanelHandle.tsx`), guardada no `localStorage` de cada navegador. O `BoardController` acompanha o tamanho do mapa com um `ResizeObserver`, e o texto do canvas é redesenhado quando a fonte Rajdhani termina de carregar.

### Regras complementares

- A régua conta a diagonal como 1 quadrado e mostra também a distância em linha reta. O livro dá o movimento em quadrados de 2 m (p.168), mas não traz regra para a diagonal.
- O cone do modelo Shotgun Shell é convenção da mesa: o livro só dá o alcance de 6 m (p.174).

### Testar em dev

1. Rode a API (portas 5080 e 5081) e o Vite.
2. A tela do jogador precisa ser servida pela porta 5081: copie `frontend/dist` para `backend/src/CyberpunkDb.Api/wwwroot`, que o git ignora.

## Arquiteturas de NET

Página `/net-architecture`. As regras ficam em `backend/src/CyberpunkDb.Application/NetArchitectures/Rules/net-architecture-rules.json`, e cada valor tem página ou a marca `complementary`, como nos outros módulos. O frontend não contém regras: gera, edita e exporta pela API (`/api/net-architectures`), que devolve o estado, o custo e os Watchers recalculados.

| Regra | Fonte |
|---|---|
| Dificuldade: DV de Password, File e Control Node; Interface "com chance" | CP:R p.210 |
| 3d6 andares; d10 7+ cria ramo; nenhum ramo antes do 3º andar; o tronco é o mais longo | CP:R p.210 |
| Lobby (1d6) nos andares 1 e 2; corpo (3d6) pela dificuldade; Black ICE e Password não repetem | CP:R p.210–211 |
| Boss Floor (tabela de uma dificuldade acima); troca de Program por outro de mesmo custo | CP:R p.211 |
| Demons (REZ, Interface, NET Actions, Combat Number) | CP:R p.212 |
| Defesas Active, Emplaced e Environmental; Active precisa de Demon | CP:R p.213–216 |
| Preço por andar, limite de Control Nodes e portabilidade; preço por DV; ICE ×2/×3 no mesmo andar; Demons; Defesas pela DV de neutralizar | CP:R p.217–218 |
| Watchers, Quiet Jack In, Cloak contra Pathfinder e contra a PER da ICE | Going Quiet p.4–5 |

O exemplo "TLB LTD" do Core (p.218) é teste: 13.500eb.

Regras complementares: a divisão dos andares entre os ramos (o livro diz "a gosto"); o limite de Demons lido como 1 a cada 6 andares arredondando para cima; os tipos de local, com pesos de defesas, dispositivos e ideias de File; o tipo de Demon por dificuldade e 1 Demon a cada 3 Control Nodes; o Netrunner inimigo, com o Interface "com chance" da dificuldade; rolar de novo o Control Node acima do limite de compra; e dispositivos civis sem custo.

A Arquitetura fica salva como JSON (`NetArchitectures.StateJson`, `jsonb` no PostgreSQL) com controle de versão: editar numa janela antiga devolve 409. "Rolar andares" mantém a forma e os andares travados; "Gerar outra" troca tudo.

## Clima de Night City

Tela `/weather`, só no frontend (`frontend/src/features/weather`): tabelas, regras e rolagens ficam em `weather.ts`, sem API nem banco. O dia atual e os 7 anteriores ficam no `localStorage` (`ncdb.weather`), guardados como valores de dados, para o texto acompanhar o idioma.

- **Fonte:** *Night City Weather*, tabelas na p.3 e regras nas p.4–5. Os itens do suplemento já estão no catálogo pela reimpressão em *Interface RED 2*.
- **Duração:** o livro manda rolar duas vezes na tabela de Strange Weather, uma para a condição e outra para a duração, então a duração pode vir de outra linha. Ao escolher um evento na tabela, vale a duração da própria linha.
- **Linha 8:** Cold Snap com Temperatura Cool ou Cold, Heat Wave com Warm ou Hot. O evento substitui a Temperatura rolada.
- **Regra nossa:** "Somar uma condição ao evento" rola de novo um 6, porque o livro só diz que uma condição comum pode acompanhar o evento.

## Dados

| Origem | O que é | Como aparece |
| --- | --- | --- |
| `Compendium` | 1 item convertido de `data/source/compendio_completo_cyberpunk_red.md` e ainda não conferido (Nanoswarm Incubator) | aviso na ficha: "não conferido com os livros" |
| `Verified` | 1.074 itens conferidos com PDFs oficiais (*Core Rulebook*, *Black Chrome*, *Black Chrome+*, *Interface RED 1 a 5*, *Edgerunners Mission Kit*, *Danger Gal Dossier*, *Danger Gal Dossier+*, *Tales of the RED: Hope Reborn*, *Hope Reborn+*, *Tales of the RED*, *12 Days of ...*, *Woodchipper's Garage*, *Toggle's Temple*, *Hornet's Pharmacy*, *All About Agents*, *Segotari Power*, *Going Quiet*, *Cyberware Enhancements*, *No Place Like Home*, *Mixing Drinks–Changing Lives*, *Invented Tech Upgrades*); correções em `data/source/errata/` | selo **CONFERIDO**, com fonte e página na ficha |
| `Demo` | nenhum no catálogo atual (os de Fashionware e roupas foram trocados pelos do *Core Rulebook*) | selo **DEMO** no card |
| `Custom` | itens cadastrados à mão em versões antigas (que tinham Administração) | selo **CUSTOM** |

O compêndio não traz alcance nem munição compatível por arma. Esses valores são **derivados da classe da arma**, com exceções para armas exóticas e combinadas. A página *Tabelas* da aplicação documenta essa regra. Itens duplicados entre tabelas do compêndio foram mantidos uma única vez.

Para regenerar o seed depois de editar o compêndio: `node tools/compendium-import/convert.mjs`. A importação atualiza os itens pelo `slug`.

O conversor aplica depois as erratas de `data/source/errata/`, um arquivo JSON por PDF conferido:

- `updates` corrige itens pelo slug. O slug não muda, então favoritos e listas continuam valendo. Em `attributes`, `null` apaga o valor.
- `additions` inclui itens que faltavam no compêndio.
- `remove` tira do catálogo entradas duplicadas do compêndio.
- `move` passa um item para outra categoria: troca `category` e `attributes` inteiros e mantém slug, textos e fonte. Ao reimportar, a aplicação recria esses itens na tabela nova e reaponta favoritos e entradas de lista.
- `source`, no topo do arquivo, vale para toda entrada que não informe a própria fonte.

Os arquivos `zz-*` rodam por último e documentam mudanças que cruzam vários livros: `zz-move-fashionware.json` e `zz-move-netrunning.json` (mudança de categoria, com os atributos conferidos), `zz-nomad-access.json` (rank de Moto dos veículos) `zz-weapon-compatibility.json` (tags "Compatível com" dos upgrades de armas) e `zz-weapon-rebalance.json` (errata Weapon Rebalance: armas que deixaram de ser Exóticas; as regras de acessório ficam em `attachments` no `weapon-rules.json`). O campo `about` de cada um diz as páginas usadas.

Itens do Edgerunners Mission Kit e do Cyberware Enhancements (era 207X) ganham " (2077)" no fim do nome no `convert.mjs`, para não confundir com as versões de 2045; a slug não muda.

Todo item tocado pela errata recebe a origem `Verified`. As notas de cada um dizem a página do PDF e o que estava errado.

Ao reimportar um catálogo atualizado, a aplicação apaga os itens que vieram de um seed anterior e não estão mais no atual (origens `Compendium`, `Verified` e `Demo`). Itens `Custom` nunca são apagados.

### Livros e DLCs que faltam

Conferido em 2026-11-12 contra a página oficial (https://rtalsoriangames.com/downloadable-content/) e o *Cyberpunk RED Checklist* v1.15 (julho de 2026). "PDF" diz se o arquivo já está em `Downloads\Cyberpunk PDFs`.

Já estão na ferramenta: Weapon Rebalance (2026-11-12, só falta a parte do Black Chrome, que manda para o Black Chrome Changelog), Core, Black Chrome, Danger Gal Dossier, Tales of the RED, Hope Reborn, Interface RED 1 a 5 (com todas as DLCs que eles reúnem: Old Guns Never Die, Single Shot Pack, Cyberchairs, Elflines, Hardened Mooks/Lieutenants/Mini Bosses, Night City Weather, Cargo Containers, 12 Days of Gunmas/Cybermas/Gearmas/REDmas, Woodchipper's Garage, Midnight with the Upload, Must Have Cyberware Deals, Spinning Your Wheels, Hornet's Pharmacy, Black Chrome+, Stickball, Dreaded Punknaught, Corporate Conapts, All About Agents, Toggle's Temple, Your New Best Friend etc.), Edgerunners Mission Kit, Karaoke Night, Cyberware Enhancements e as DLCs avulsas Tales of the RED+, Danger Gal Dossier+, Hope Reborn+, Mixing Drinks–Changing Lives, No Place Like Home, 12 Days of Cutiemas e Vehiclemas, Going Quiet, Segotari Power e Invented Tech Upgrades.

**Livros pagos que faltam**

| Livro | O que traria | PDF |
|---|---|---|
| Night City 2045 (CR3141, digital abr/2026) | 600+ locais, 99 fichas de NPC, 73 organizações; maior lacuna (Compêndio de NPCs, gangues, itens) | não |
| Single Player Mode (CR3121, set/2025) + DLC Single Player Mode+ | tabelas de jogo solo e geradores de trama/pessoas, combate e Netrunning abreviados | não |
| Data Pack (CR3021) | 6 missões screamsheet e 6 listas "20 things" (pessoas, lugares, itens) | não |
| Jumpstart Kit (CR3000) | regras antigas, missões já convertidas pela DLC Jumpstart Kit Conversion Guide; prioridade baixa | não |
| Easy Mode | quickstart que repete o Core; prioridade baixa | não |

GM Screen, Netrunning Deck e Trauma Deck só repetem regras do Core, e os 4 itens do Micro Chrome foram reimpressos em outros livros: nada a importar.

**DLCs fora de qualquer Interface RED e fora da ferramenta**

| DLC | O que traria | PDF |
|---|---|---|
| Night Market Index v1.24 | lista oficial de todos os itens com preço e fonte; o `night-market-index.json` local veio da v1.1, então diferenças apontam itens faltando | não (só v1.1) |
| Night City Gang Guide (jun/2026) | gangues para o gerador (§5 do MAP tem 23) | não |
| Everyday People (jan/2026) | NPCs comuns para o Compêndio e o gerador | não |
| Night City Tarot (out/2021) | lesões críticas alternativas para `/tables` | não |
| Hot Pursuit (mai/2024) | regras de perseguição para combate e Mesa | não |
| The Sawtooth (dez/2023) | veículo do crossover com Car Wars; está no Night Market Index, falta no catálogo (sumiu da página de DLCs) | não |
| Rockerboy Index (jun/2025) | índice de material de Rockerboy; avaliar o que é novo | não |
| So, You Missed Gen Con (ago/2025) | fichas prontas / NPCs | não |
| Elflines Online: Magic Returns (mai/2025) | terceira DLC de ELO (as duas primeiras vieram pelo Interface 1) | não |
| Seeing Double (fev/2026), Night City Hook Book (mai/2026) | missão e ganchos; conferir NPCs e itens | não |
| Night City Nightmares v1.1, Con Jobs 2026 partes 1 e 2 | novas depois do checklist v1.15; conferir NPCs e itens | não |
| Rules FAQ v1.3 | respostas oficiais de regras para conferir com os JSON de regras | não |

Opcionais (assets, sem dados de jogo): Night City Atlas e Megatoken Pack (mapas e tokens para a Mesa), Night City Gang Logos e 100 Logos (gangues), Nomad Presents Radio. Sem nada a importar: Listen Up! (JonJonTheWise e Rob Mulligan), Edgerunners Folio e fichas, Screamsheet Kit, Fossilized Violence e as fichas de actual play (Fin Diesel & Lucky, High Shelf Gaming, Dark Future Dice).

Regras dos Interface que entraram só como itens, sem tela própria: Digital Dating (Date Path), Salvaging Night City, Breaking Your Stuff, Chasing the Rabbit, Achievements and Loot Boxes, Did Someone Say Murder?, Screamsheet Generator e Elflines Online the TCG.

## Idiomas

A interface tem inglês (padrão) e português do Brasil. A escolha fica no `localStorage` (`ncdb.lang`), e trocar recarrega a página.

- **Textos da interface:** `t('texto em pt', 'text in en')` ([frontend/src/i18n/index.ts](../frontend/src/i18n/index.ts)). O idioma é fixo durante a sessão, então `t` pode ser chamado fora de componentes, inclusive em constantes de módulo.
- **Dados do servidor** (catálogo, regras, schema das categorias, rótulos dos enums) continuam canônicos em português no banco e nos arquivos de regras. O frontend traduz na exibição com `tv(texto)`, que consulta [frontend/src/i18n/data-en.json](../frontend/src/i18n/data-en.json) (texto pt → en). O que não estiver no dicionário aparece em português. Ao adicionar itens ou regras com texto novo, acrescente as traduções nesse arquivo.
- **Mensagens da API:** o cliente manda `Accept-Language` (`pt-BR` ou `en-US`), e um middleware em `Program.cs` chama `L.Use(...)`. O parâmetro `?lang=` também funciona, por exemplo para downloads abertos direto no navegador. No backend, use `L.T("pt", "en")` para mensagens e `L.D(texto)` para um texto das regras ou do catálogo que entra numa mensagem; `L.D` lê o mesmo `data-en.json`, embutido no assembly `CyberpunkDb.Application`. Sem requisição (testes unitários), `L` fica em português. Os testes de integração mandam `pt-BR` (`ApiFactory`). A janela do console e os logs seguem o idioma do Windows (`L.ForSystem`).
- **Não traduzir** valores que o código compara ou grava: ids, valores de enum, as condições `Morto` e `Inconsciente` e os slugs.

## Observações

- Não há autenticação. Os favoritos, as listas, os personagens, os Night Markets e as Arquiteturas de NET servem a um único perfil local. Coloque a API atrás de autenticação antes de expô-la publicamente. A exceção é a porta dos jogadores da Mesa Virtual, feita para ir à internet: ela só responde à mesa e exige o link do assento.
- Os efeitos visuais (scanlines, glitch, animações, intensidade do neon, skyline) podem ser desligados na engrenagem do cabeçalho. A preferência do sistema por movimento reduzido é respeitada.
