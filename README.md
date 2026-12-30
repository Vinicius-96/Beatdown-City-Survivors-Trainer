# Beatdown City Survivors Trainer

**Português** · [English](#english)

Trainer gratuito para jogar **Beatdown City Survivors** sozinho e offline, na versão da Microsoft Store e do PC Game Pass. São 18 mods em um único arquivo, sem instalação e sem pedir administrador.

![Janela do trainer com os 18 mods](interface.png)

**[Abrir o guia com a versão interativa](https://vinicius-96.github.io/Beatdown-City-Survivors-Trainer/)**: experimente a janela no navegador e veja o que cada mod faz. Para abrir em outra guia, use Ctrl + clique ou o link do quadro **About**.

> **Projeto independente.** Não é um produto oficial e não tem vínculo com a NuChallenger nem com a Microsoft. Beatdown City Survivors pertence aos seus donos.

## Versões e requisitos

| | |
|---|---|
| Trainer | 1.0.0 |
| Jogo | 1.0.7.0, a única versão aceita |
| Loja | Compatível com Microsoft Store e PC Game Pass |
| Windows | Windows 11 |
| Idiomas | Português e inglês |
| Linguagens de programação | C#, C++, XAML e PowerShell |

Em qualquer outra versão do jogo, os mods ficam desligados de propósito. A versão da Steam não é compatível.

## Como usar

1. Baixe `BeatdownCitySurvivors_Trainer_v1.0.0.exe` na página **Releases** deste repositório.
2. Abra o trainer e o jogo, em qualquer ordem. A conexão é automática.
3. Comece uma partida. Na base, os mods ficam indisponíveis.
4. Ligue os mods pela janela ou pelos atalhos.

"Num" é o teclado numérico, com o Num Lock ligado. "Ctrl" funciona com os números de cima e com os do teclado numérico. **Redefinir tudo** desliga todos os mods, e fechar o trainer também.

Para remover, apague o arquivo e a pasta `%LOCALAPPDATA%\Beatdown City Survivors Trainer`.

## Mods

Os multiplicadores vão de 1 a 10.

| Atalho | Mod | O que faz |
|---|---|---|
| Num 1 | Vida infinita / Infinite Health | Mantém a vida cheia. Um golpe maior que a vida inteira ainda derruba |
| Num 2 | Invencibilidade / Invincibility | Golpes, fogo, choque, veneno e sangramento não tiram vida |
| Num 3 | Multiplicador de dano / Damage Multiplier | Aumenta o dano das armas e dos golpes |
| Num 4 | Morte com 1 golpe / One-Hit Kills | Um golpe derrota os inimigos, inclusive chefes |
| Num 5 | Velocidade de ataque / Attack Speed | As armas atacam mais vezes |
| Num 6 | Armas sem recarga / No Weapon Cooldown | As armas quase não esperam entre ataques |
| Num 7 | Velocidade de movimento / Movement Speed | O personagem anda mais rápido |
| Num 8 | Dash sem espera / No Dash Cooldown | O dash volta quase na hora |
| Num 9 | Habilidade sempre pronta / Ability Always Ready | A habilidade especial fica carregada |
| Ctrl 1 | Dinheiro infinito / Infinite Money | Mantém pelo menos 999 na partida |
| Ctrl 2 | Multiplicador de dinheiro / Money Multiplier | Aumenta o dinheiro ganho |
| Ctrl 3 | Fichas infinitas / Infinite Tokens | Mantém pelo menos 10 fichas |
| Ctrl 4 | Multiplicador de XP / XP Multiplier | Aumenta a experiência ganha |
| Ctrl 5 | Multiplicador de sorte / Luck Multiplier | Mais opções ao subir de nível, itens melhores, mais críticos e esquivas |
| Ctrl 6 | Trocas infinitas / Infinite Rerolls | Mantém pelo menos 9 trocas e 9 banimentos |
| Ctrl 7 | Compras grátis no Farooq / Free Farooq Shop | Tudo o que ele vende sai de graça, menos a gorjeta |
| Ctrl 8 | Alcance de coleta / Pickup Range | Pega itens de mais longe |
| Ctrl 9 | Velocidade do jogo / Game Speed | Acelera a partida inteira, inclusive os inimigos |

## Antes de usar, saiba

- **Só para um jogador e offline.**
- **O que você ganha fica no save.** No fim da partida, o dinheiro e as fichas que sobraram viram dinheiro permanente, e isso não tem volta.

## Segurança

O trainer não usa a internet, não coleta dados, não altera arquivos do jogo e não pede administrador. Ele lê e muda valores do jogo na memória do computador, e por isso um antivírus pode desconfiar dele.

**O arquivo não tem assinatura digital.** O Windows pode avisar ou bloquear. Não desligue suas proteções: se o arquivo for bloqueado, não o use nesse computador. Detalhes em [SECURITY.md](SECURITY.md).

### Conferir o arquivo

No PowerShell, na pasta do download:

```powershell
Get-FileHash .\BeatdownCitySurvivors_Trainer_v1.0.0.exe
```

O resultado deve ser igual a este SHA-256, sem diferença entre maiúsculas e minúsculas:

```text
f8614fd792fa20ba608578558acfe42950560fbbc69d6ac5106ddc542b570c46
```

Isso prova que o arquivo é o mesmo que foi publicado, não que ele é livre de riscos. Ainda não há análise no VirusTotal.

## Problemas conhecidos

- Com a invencibilidade, a vida pode piscar 1 ponto: o jogo sempre tira pelo menos 1 e o trainer devolve.
- Velocidade do jogo em valores altos exige mais do computador.
- As partidas completas de teste foram com a Cobra, no modo Hardcore, e parte dos testes foi com um segundo personagem. Os outros ainda não foram testados.
- Se um atalho não funcionar, outro programa pode estar usando a mesma tecla. Use a janela.
- Quando o jogo for atualizado, o trainer vai mostrar "Versão do jogo não suportada" até sair uma versão nova dele.

## Código-fonte

O código está neste repositório: C#, C++, XAML e PowerShell. Para compilar, veja [docs/BUILD.md](docs/BUILD.md).

## Licença

Licença [MIT](LICENSE): você pode baixar, usar, modificar e repassar o trainer, desde que **dê crédito a Vinicius**, mantendo o aviso de direitos autorais e o texto da licença. As fontes e o runtime da Microsoft têm [licenças próprias](THIRD-PARTY-NOTICES.md). Mudanças de cada versão: [CHANGELOG.md](CHANGELOG.md).

---

## English

Free trainer for playing **Beatdown City Survivors** solo and offline, for the Microsoft Store and PC Game Pass version. It has 18 mods in a single file, with no installation and no administrator rights. The table above has the English name of each mod.

**[Open the guide with the interactive version](https://vinicius-96.github.io/Beatdown-City-Survivors-Trainer/)**: try the window in your browser and see what each mod does. To open it in a new tab, use Ctrl + click or the link in the **About** box.

> **Independent project.** Not an official product and not affiliated with NuChallenger or Microsoft. Beatdown City Survivors belongs to its owners.

| | |
|---|---|
| Trainer | 1.0.0 |
| Game | 1.0.7.0, the only version accepted |
| Store | Compatible with Microsoft Store and PC Game Pass |
| Windows | Windows 11 |
| Programming languages | C#, C++, XAML and PowerShell |

**How to use**

1. Download `BeatdownCitySurvivors_Trainer_v1.0.0.exe` from the **Releases** page of this repository.
2. Open the trainer and the game in any order. It connects by itself.
3. Start a run. Mods are not available in the hub.
4. Turn mods on in the window or with the hotkeys. Num is the numeric keypad, with Num Lock on.

**Good to know**

- Single-player and offline only. The Steam version is not supported.
- What you earn stays in your save: leftover money and tokens become permanent money when the run ends, and this cannot be undone.
- It does not use the internet, collect data, change game files or ask for administrator rights.
- The file is **not signed**, so Windows or your antivirus may warn about it or block it. Keep your protection on. See [SECURITY.md](SECURITY.md#english).
- To remove it, delete the file and the folder `%LOCALAPPDATA%\Beatdown City Survivors Trainer`.

**Source code:** it is in this repository. To build it, see [docs/BUILD.md](docs/BUILD.md#english).

[MIT](LICENSE) license: you may download, use, modify and share the trainer as long as you **credit Vinicius**, keeping the copyright notice and the license text. The fonts and the Microsoft runtime have [their own licenses](THIRD-PARTY-NOTICES.md).
