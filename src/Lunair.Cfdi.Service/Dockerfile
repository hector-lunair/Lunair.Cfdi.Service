# Build from the repository root:
#   docker build --platform linux/amd64 -f src/Lunair.Cfdi.Service/Dockerfile -t lunair-cfdi .

# The SDK runs on the build machine's own architecture and compiles for the target one.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0-resolute AS build
ARG TARGETARCH
WORKDIR /source

# Restore separately, so that packages are only downloaded again when the project file changes.
COPY src/Lunair.Cfdi.Service/Lunair.Cfdi.Service.csproj src/Lunair.Cfdi.Service/
RUN dotnet restore src/Lunair.Cfdi.Service -a $TARGETARCH -p:PublishReadyToRun=true

# The project embeds the schemas.
COPY schemas/cfdi40/ schemas/cfdi40/
COPY src/Lunair.Cfdi.Service/ src/Lunair.Cfdi.Service/
# ReadyToRun precompiles the app for a faster start, which matters because it stops when nobody uses it.
RUN dotnet publish src/Lunair.Cfdi.Service --no-restore -a $TARGETARCH --no-self-contained \
    -p:PublishReadyToRun=true -o /app

# Chiseled: no shell or package manager. "extra" adds the time zone data that CFDI dates need.
FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra
WORKDIR /app
COPY --from=build /app .
# Non-root user built into the .NET images. The app listens on port 8080.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Lunair.Cfdi.Service.dll"]
