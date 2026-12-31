# Brisa para Windows

Versão independente para Windows do projeto [Brisa original](https://github.com/pinhoco/Brisa), preservando o projeto original para macOS sem alterações.

## Tecnologias
- C# / .NET 10
- WPF com controles nativos do Windows
- Microsoft Edge WebView2
- Inno Setup para o instalador

## Funcionalidades implementadas nesta etapa
- Sete seções independentes: Inscrições, Assistir mais tarde, Indicações, Histórico, Playlists, Canais e Música.
- Páginas WebView2 independentes que compartilham o mesmo perfil local, mantendo cookies e login entre as seções.
- Scripts originais do Brisa (CSS e JavaScript) adaptados para WebView2.
- Remoção de Shorts e reformulação visual das páginas do YouTube.
- Layout responsivo das grades de vídeos.
- Modo cinema com controles próprios, atalhos do player e restauração da janela.
- Pesquisa no YouTube, voltar, avançar e recarregar.
- Preferências persistentes: tema, idioma, zoom, recomendações e pré-carregamento.
- Links externos abertos no navegador padrão; YouTube e Google permanecem no aplicativo.

## Dados locais
- Perfil do navegador: `%LOCALAPPDATA%\Brisa-Windows\WebView2`
- Configurações: `%APPDATA%\Brisa-Windows\settings.json`

## Desenvolver
Requisitos: Windows 10/11 x64 e .NET 10 SDK.

~~~powershell
dotnet restore
dotnet run --project .\src\Brisa.Windows\Brisa.Windows.csproj
~~~

## Gerar o instalador
~~~powershell
dotnet publish .\src\Brisa.Windows\Brisa.Windows.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o .\publish\win-x64
Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile '.\publish\win-x64\MicrosoftEdgeWebView2Setup.exe'
~~~

Depois, compile `installer\Brisa.iss` com o Inno Setup 6. O instalador instala o WebView2 Runtime se ele ainda não estiver disponível no Windows.

## Limitações em validação
- O login Google depende das políticas do próprio Google para navegadores incorporados; não há garantia até o teste em Windows.
- Recursos do YouTube podem mudar e exigir ajustes nos seletores CSS/JavaScript.
- Esta versão ainda precisa de testes funcionais em Windows 10/11 e de validação do instalador.
