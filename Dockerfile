FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY HookBridge.API/HookBridge.API.csproj HookBridge.API/
RUN dotnet restore HookBridge.API/HookBridge.API.csproj
COPY HookBridge.API/ HookBridge.API/
RUN dotnet publish HookBridge.API/HookBridge.API.csproj -c Release -o /out --no-restore

FROM runtime AS final
WORKDIR /app
COPY --from=build /out .
ENTRYPOINT ["dotnet", "HookBridge.API.dll"]
