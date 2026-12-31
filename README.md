# Beatdown City Survivors Trainer

Trainer gratuito para jogar **Beatdown City Survivors** sozinho e offline, na versão da Microsoft Store e do PC Game Pass. São 18 mods em um único arquivo, sem instalação e sem pedir administrador.

![Janela do trainer com os 18 mods](interface.png)

**[Abrir o guia com a versão interativa](https://vinicius-96.github.io/Beatdown-City-Survivors-Trainer/)**: experimente a janela no navegador e veja o que cada mod faz. Para abrir em outra guia, use Ctrl + clique ou o link do quadro **About**.

> **Projeto independente.** Não é um produto oficial e não tem vínculo com a NuChallenger nem com a Microsoft. Beatdown City Survivors pertence aos seus donos.

> **Aviso sobre o antivírus:** em 30/12/2026, a Microsoft analisou este arquivo, concluiu que ele não é malware e removeu a detecção. Se o antivírus ainda acusar, atualize-o e baixe de novo. Como o trainer não tem assinatura digital, o Windows ainda pode mostrar um aviso ao abrir. Se ele for bloqueado, não desligue sua proteção.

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

Isso prova que o arquivo é o mesmo que foi publicado, não que ele é livre de riscos.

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
