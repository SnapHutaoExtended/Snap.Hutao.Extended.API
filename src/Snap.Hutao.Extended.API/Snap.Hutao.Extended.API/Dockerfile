FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS base
WORKDIR /app
EXPOSE 8080

ENV TZ="Asia/Shanghai"

FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build
WORKDIR /src
COPY ["Snap.Hutao.Extended.API/Snap.Hutao.Extended.API.csproj", "Snap.Hutao.Extended.API/"]
RUN dotnet restore "Snap.Hutao.Extended.API/Snap.Hutao.Extended.API.csproj"
COPY . .
WORKDIR "/src/Snap.Hutao.Extended.API"
RUN dotnet build "Snap.Hutao.Extended.API.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "Snap.Hutao.Extended.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Snap.Hutao.Extended.API.dll"]
