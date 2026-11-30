# Windows x64 на GitHub Releases · 2026-11-29

- Публикуем тестовые сборки в репозитории игры как prerelease. Новый тег указывает на коммит сборки. [GitHub REST API — Releases](https://docs.github.com/en/rest/releases/releases#create-a-release)
- Штатный архив игры включает Unity Player, DLL, папку данных, инструкции и лицензии. Запуск через `Start-Menu.cmd`. Загружаем ZIP и SHA-256, подтверждаем размер и хеш через API перед публикацией. [GitHub REST API — Release assets](https://docs.github.com/en/rest/releases/assets#upload-a-release-asset)
