FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["TianShiTools.Web/TianShiTools.Web.csproj", "TianShiTools.Web/"]
RUN dotnet restore "TianShiTools.Web/TianShiTools.Web.csproj"
COPY . .
WORKDIR "/src/TianShiTools.Web"
RUN dotnet build "./TianShiTools.Web.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./TianShiTools.Web.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "TianShiTools.Web.dll"]
