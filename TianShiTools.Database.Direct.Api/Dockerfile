FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Packages.props", "."]
COPY ["TianShiTools.Database.Direct.Api/TianShiTools.Database.Direct.Api.csproj", "TianShiTools.Database.Direct.Api/"]
COPY ["TianShiTools.Database.Common/TianShiTools.Database.Common.csproj", "TianShiTools.Database.Common/"]
COPY ["TianShiTools.AssetBundle/TianShiTools.AssetBundle.csproj", "TianShiTools.AssetBundle/"]
COPY ["BydTools.VFS/BydTools.VFS.csproj", "BydTools.VFS/"]
COPY ["WwiseParserLib/WwiseParserLib.csproj", "WwiseParserLib/"]
RUN dotnet restore "TianShiTools.Database.Direct.Api/TianShiTools.Database.Direct.Api.csproj"

COPY ["TianShiTools.Database.Direct.Api/", "TianShiTools.Database.Direct.Api/"]
COPY ["TianShiTools.Database.Common/", "TianShiTools.Database.Common/"]
COPY ["TianShiTools.AssetBundle/", "TianShiTools.AssetBundle/"]
COPY ["BydTools.VFS/", "BydTools.VFS/"]
COPY ["WwiseParserLib/", "WwiseParserLib/"]
RUN dotnet publish "TianShiTools.Database.Direct.Api/TianShiTools.Database.Direct.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

FROM registry.cn-hangzhou.aliyuncs.com/zero-tools/tianshi-tool-api-runtime:latest
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "TianShiTools.Database.Direct.Api.dll"]
