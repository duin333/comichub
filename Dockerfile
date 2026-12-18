
# Stage 1: Build ASP.NET Core application
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ComicApi/ComicApi.csproj ComicApi/
RUN dotnet restore ComicApi/ComicApi.csproj

COPY . .
RUN dotnet publish ComicApi/ComicApi.csproj -c Release -o /app/publish --no-restore

# Stage 2: Run application
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 libgomp1 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://0.0.0.0:10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "ComicApi.dll"]
