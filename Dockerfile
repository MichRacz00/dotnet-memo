FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY MemoApp.slnx ./
COPY src/MemoApp/MemoApp.csproj src/MemoApp/
RUN dotnet restore src/MemoApp/MemoApp.csproj
COPY src/ src/
RUN dotnet publish src/MemoApp/MemoApp.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MemoApp.dll"]