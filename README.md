# Brisa-Windows

Aplicativo desktop para Windows inspirado no projeto [Brisa](https://github.com/pinhoco/Brisa).
Projeto independente; o repositório original para macOS não é modificado.

## Tecnologias
- C# / .NET 10 LTS
- WPF
- Microsoft Edge WebView2
- Inno Setup

## Requisitos de desenvolvimento
- Windows 10/11 x64
- .NET 10 SDK
- Visual Studio 2022 ou Build Tools com workload .NET desktop
- Inno Setup 6 (para gerar o instalador)

## Executar
```powershell
dotnet restore
dotnet run --project .\src\Brisa.Windows\Brisa.Windows.csproj
```

## Publicar
```powershell
dotnet publish .\src\Brisa.Windows\Brisa.Windows.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -o .\publish\win-x64
```
Abra `installer\Brisa.iss` no Inno Setup para gerar o instalador.

## Estado
Fundação inicial: janela WPF, WebView2 persistente, navegação entre seções e comandos básicos.
As funcionalidades avançadas (injeção dos scripts originais, filtro de Shorts, cinema próprio,
preferências e idiomas) ainda precisam ser portadas e validadas.
