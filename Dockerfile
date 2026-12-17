FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY SakhaSpeechVoiceBot.Application/SakhaSpeechVoiceBot.Application.csproj SakhaSpeechVoiceBot.Application/
COPY SakhaSpeechVoiceBot.Infrastructure/SakhaSpeechVoiceBot.Infrastructure.csproj SakhaSpeechVoiceBot.Infrastructure/
COPY SakhaSpeechVoiceBot/SakhaSpeechVoiceBot.csproj SakhaSpeechVoiceBot/
RUN dotnet restore SakhaSpeechVoiceBot/SakhaSpeechVoiceBot.csproj

COPY . .
RUN dotnet publish SakhaSpeechVoiceBot/SakhaSpeechVoiceBot.csproj -c Release --no-restore -o /app/publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:9.0
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish/ ./
USER $APP_UID
ENTRYPOINT ["dotnet", "SakhaSpeechVoiceBot.dll"]
