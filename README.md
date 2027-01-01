# Brisa para Windows

Versão independente para Windows do projeto [Brisa original](https://github.com/pinhoco/Brisa), preservando o projeto original para macOS sem alterações.

## Tecnologias
- C# / .NET 10
- WPF e Microsoft Edge WebView2
- Velopack para instalação e atualização automática
- GitHub Actions para compilar e publicar versões

## Atualização automática
Cada commit na branch `main` dispara uma compilação Windows. Somente quando a compilação termina com sucesso, o GitHub Actions publica uma nova versão nas GitHub Releases usando Velopack.

O aplicativo verifica atualizações automaticamente ao iniciar e também oferece o botão **Atualizar** na barra superior. Quando encontra uma versão nova, pergunta se deseja instalar; baixa o pacote, valida a integridade e reinicia o Brisa já atualizado.

- Canal: `win`
- Repositório de atualizações: [Leinimer/Brisa-Windows Releases](https://github.com/Leinimer/Brisa-Windows/releases)
- Identificador Velopack: `Brisa`
- Versão gerada por build: `1.0.RUN_NUMBER`

As versões são publicadas apenas para commits na `main`; builds de pull request apenas compilam e empacotam para validação, sem publicar atualizações para usuários.

## Migração da instalação antiga
A versão anterior usava Inno Setup e instalava em `Program Files`. O atualizador Velopack usa instalação por usuário em `%LOCALAPPDATA%\Brisa`. Para habilitar as atualizações automáticas, é necessário fazer esta migração uma única vez: fechar o Brisa, desinstalar a versão antiga pelo Windows e instalar o novo `Brisa-Setup.exe` publicado em Releases.

As preferências e os dados do navegador ficam fora da pasta do aplicativo e são preservados:
- Perfil WebView2: `%LOCALAPPDATA%\Brisa-Windows\WebView2`
- Configurações: `%APPDATA%\Brisa-Windows\settings.json`

Depois dessa migração inicial, as atualizações são instaladas pelo próprio Brisa, sem reinstalações manuais.

## Funcionalidades
- Inscrições, Assistir mais tarde, Indicações, Histórico, Playlists, Canais e Música.
- Páginas WebView2 independentes com perfil compartilhado.
- CSS/JavaScript do Brisa adaptados ao Windows 11.
- Remoção de Shorts, layout responsivo e modo cinema.
- Tela cheia real do monitor para vídeos do YouTube.
- Pesquisa, voltar, avançar e recarregar.
- Temas claro/escuro, português/inglês/espanhol, zoom e preferências persistentes.
- Pré-carregamento opcional de abas.

## Desenvolver
Requisitos: Windows 10/11 x64 e .NET 10 SDK.

~~~powershell
dotnet restore
dotnet run --project .\src\Brisa.Windows\Brisa.Windows.csproj
~~~

Observação: execução via Visual Studio/CLI não é uma instalação Velopack e, portanto, não recebe atualizações automáticas. Teste o atualizador instalando o `Brisa-Setup.exe` publicado em Releases.

## Limitações em validação
- O login Google depende das políticas do próprio Google para navegadores incorporados.
- Mudanças no YouTube podem exigir ajustes nos seletores CSS/JavaScript.
- A primeira instalação Velopack exige migração única da antiga instalação Inno Setup.
