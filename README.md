<p align="right">
  <img src="docs/flag-br.svg" width="30" alt="Português" title="Português (você está aqui)">&nbsp;
  <a href="README.en.md"><img src="docs/flag-us.svg" width="30" alt="Read in English" title="Read in English"></a>
</p>

<p align="center">
  <img src="assets/deskhop.svg" width="128" alt="Logo do Deskhop">
</p>

<h1 align="center">Deskhop</h1>

<p align="center">
  Monitorzinhos na barra de tarefas do Windows 11, um para cada área de trabalho.<br>
  Clique para pular, passe o mouse para ver o que está aberto, arraste uma janela até um monitor para mandá-la para lá.
</p>

<p align="center">
  <a href="https://github.com/mayroncachina/deskhop/releases/latest"><img src="https://img.shields.io/github/v/release/mayroncachina/deskhop?sort=semver&label=vers%C3%A3o" alt="Última versão"></a>
  <a href="https://github.com/mayroncachina/deskhop/actions/workflows/release.yml"><img src="https://github.com/mayroncachina/deskhop/actions/workflows/release.yml/badge.svg?branch=main" alt="Status da compilação"></a>
  <a href="https://github.com/mayroncachina/deskhop/releases"><img src="https://img.shields.io/github/downloads/mayroncachina/deskhop/total" alt="Downloads"></a>
  <img src="https://img.shields.io/badge/Windows-11-0078D4" alt="Windows 11">
  <img src="https://img.shields.io/badge/.NET_Framework-4.x-512BD4?logo=dotnet&logoColor=white" alt=".NET Framework 4.x">
  <a href="LICENSE"><img src="https://img.shields.io/github/license/mayroncachina/deskhop?label=licen%C3%A7a" alt="Licença: Apache 2.0"></a>
</p>

<p align="center">
  <img src="docs/demo.pt.gif" alt="Animação: janelas empilhadas em uma tela se separam em três áreas de trabalho; um clique no monitor 3 pula direto para lá; passar o mouse sobre um monitor mostra os aplicativos dele; uma janela é arrastada para outro monitor; Alt + número faz o mesmo pelo teclado">
</p>

<p align="center">
  <a href="https://github.com/mayroncachina/deskhop/releases/latest/download/Deskhop.exe"><img src="docs/download.pt.svg" width="460" alt="Baixar o Deskhop para Windows 11"></a>
</p>

## O que você vê

Cada área de trabalho ganha um monitorzinho ao lado do relógio. A tela dele mostra a situação num relance:

| Tela | Significado |
|---|---|
| Acesa na cor de destaque | A área em que você está |
| Acesa em cinza | Tem janelas abertas |
| Escura, só o contorno | Vazia |
| Tracejada, com **+** | Cria uma nova área de trabalho |

Se você deu um nome à área de trabalho na Visão de Tarefas, o monitor mostra o nome no lugar do número.

## O que dá para fazer

- **Clique** em um monitor para ir para aquela área de trabalho.
- **Passe o mouse** sobre um monitor para ver os aplicativos abertos nele, com os ícones. Aplicativos com várias janelas mostram a quantidade.
- **Arraste uma janela** pela barra de título e solte em um monitor para movê-la para aquela área. A janela mantém o tamanho e a posição, e você continua onde está.
- **Gire a roda do mouse** sobre a barra para ir para a área seguinte ou a anterior.
- Aperte de **Alt + 1** a **Alt + 9** para pular direto para uma área de trabalho.
- **Arraste a barra** para colocá-la onde quiser. Ela lembra o lugar.
- **Clique com o botão direito** para: criar uma área de trabalho, fechar a atual, iniciar com o Windows, voltar para a posição padrão, ver a tela Sobre e sair.

O Deskhop acompanha o tema do Windows (claro ou escuro) e a cor de destaque, se esconde quando um aplicativo está em tela cheia e aparece em português ou inglês, conforme o idioma do seu Windows.

## Instalar

1. [Baixe o `Deskhop.exe`](https://github.com/mayroncachina/deskhop/releases/latest/download/Deskhop.exe). As versões anteriores estão em [Releases](../../releases).
2. Coloque em uma pasta só dele, por exemplo `C:\Users\<você>\Deskhop`, e execute.
3. Clique com o botão direito na barra e marque **Iniciar com o Windows** se quiser que ele abra sempre que você entrar.

É um único executável de uns 140 KB. Não tem instalador nem serviço, e só depende do .NET Framework 4.x que já vem com o Windows.

O SmartScreen do Windows pode avisar, na primeira vez, que o aplicativo não é assinado. Escolha **Mais informações → Executar assim mesmo**, ou compile você mesmo (abaixo).

## Compilar

O Windows já traz o compilador C# de que o Deskhop precisa, então não há nada para instalar:

```powershell
.\build.ps1
```

O resultado fica em `dist\Deskhop.exe`.

Dois scripts geram de novo as imagens do repositório. Você só precisa deles se mudar o que eles desenham:

- `tools\make-icon.ps1` cria o ícone do aplicativo e o PNG da logo a partir de `assets\deskhop.svg`.
- `tools\make-story.ps1 -Gif` cria a animação acima, em português (`docs\demo.pt.gif`) e em inglês (`docs\demo.gif`). Sem `-Gif`, ele exporta o vídeo vertical para redes sociais em `dist\deskhop-story.mp4`. Os dois precisam do Edge ou do Chrome.

## Versões

Cada merge na `main` que muda o aplicativo compila e publica uma [release](../../releases) com o `Deskhop.exe` e o histórico de mudanças. O [git-cliff](https://git-cliff.org) escolhe a versão e escreve as notas a partir das mensagens de commit, que seguem o padrão [Conventional Commits](https://www.conventionalcommits.org/pt-br): `fix:` aumenta o último número, `feat:` o do meio e `feat!:` o primeiro.

## Requisitos

- Windows 11. Para mover janelas arrastando, é preciso ter a versão 24H2 ou mais nova (veja abaixo).
- O Windows 10 não foi testado.

## Como funciona

- **Ir para a área seguinte ou a anterior** envia o mesmo atalho `Win + Ctrl + ←/→` que você apertaria, então usa a animação do próprio Windows.
- **Pular mais longe** vai direto para a área escolhida, sem passar pelas do meio. Usa a mesma interface interna que move janelas (abaixo). Se uma atualização do Windows a quebrar, o Deskhop volta a usar o atalho, uma área de cada vez.
- **A lista de áreas, os nomes e a área atual** vêm das chaves de registro do Explorer em `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops`.
- **Quais janelas estão em cada área** vem da API documentada `IVirtualDesktopManager`.
- **Mover a janela de outro programa** não tem API pública no Windows. O Deskhop usa a interface interna `IVirtualDesktopManagerInternal` do Explorer, que a Microsoft muda entre as grandes versões do Windows. Se uma atualização a quebrar, o Deskhop avisa que não conseguiu mover a janela, e o resto continua funcionando.
- **A barra** é uma janela em camadas, desenhada com transparência em cada pixel, por isso os monitores ficam direto na barra de tarefas, como ícones nativos.

## Desinstalar

Clique com o botão direito na barra, desmarque **Iniciar com o Windows**, escolha **Sair** e apague a pasta do `Deskhop.exe`.

## Observação

Este projeto não tem relação com o [DeskHop](https://github.com/hrvach/deskhop) do hrvach, um aparelho para usar o mesmo teclado e mouse em dois computadores.

## Licença

[Apache License 2.0](LICENSE)
