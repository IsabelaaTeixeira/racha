# Etapa 1: restaura, compila e publica a API com o SDK do .NET
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 AS build

# Sem a telemetria do .NET (que é ligada por padrão) e sem a mensagem de boas-vindas
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

WORKDIR /src

# Dependências antes do código: o Docker reaproveita esta camada enquanto nenhum destes
# arquivos mudar. A restauração é travada: só baixa o que está no packages.lock.json, conferindo
# o hash, a assinatura (nuget.config) e as vulnerabilidades conhecidas (Directory.Build.props).
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/Racha.Api/Racha.Api.csproj src/Racha.Api/packages.lock.json src/Racha.Api/
RUN dotnet restore src/Racha.Api/Racha.Api.csproj --locked-mode

COPY src/Racha.Api/ src/Racha.Api/
RUN dotnet publish src/Racha.Api/Racha.Api.csproj --configuration Release --no-restore --output /app

# Etapa 2: imagem final "chiseled", só com o runtime do ASP.NET e o mínimo do Ubuntu. Não tem
# shell nem gerenciador de pacotes, então quem invadisse a API não teria ferramentas à mão.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:7c625e44e5d588b4d7b2a913e94ca4bd5098ce47442da404829e4c7936a764e1

WORKDIR /app
COPY --from=build /app ./

# A porta que o Caddy (api:8000) e o Vite, em desenvolvimento, esperam
ENV ASPNETCORE_HTTP_PORTS=8000
EXPOSE 8000

# Usuário comum que a imagem já traz (uid 1654), nunca root
USER $APP_UID

ENTRYPOINT ["dotnet", "Racha.Api.dll"]
