# Политика безопасности / Security policy

## Сообщение об уязвимости

Не публикуй уязвимости, доказательства с личными данными и рабочие секреты в открытых Issues или pull requests. Если для репозитория доступна кнопка **Report a vulnerability** во вкладке Security, используй её для конфиденциального отчёта. Если она недоступна, сначала свяжись с владельцем по согласованному приватному каналу и запроси способ безопасной передачи материалов. Публичный контактный адрес пока не заявлен.

В кратком отчёте укажи затронутую версию Sky и Windows, браузер/расширение (если применимо), последствия, минимальные шаги на тестовых данных и возможное исправление. Не проверяй проблему на чужих данных или аккаунтах. Не отправляй API-ключи, токены, пароли, закрытые ключи, данные профиля браузера или чувствительные фрагменты. Перед отправкой `diagnostic.log` вручную проверь содержимое на личные данные и удали их; лучше предоставь короткое обезличенное описание ошибки.

### Проверяемая версия

Текущая подготовленная сборка — 3.5.11. Утверждённого графика поддержки, срока исправлений или сертификации безопасности пока нет. Список публичных релизов проверяй во вкладке Releases.

## Reporting vulnerabilities (English)

Please use **Report a vulnerability** in the Security tab if private reporting is enabled. Otherwise contact the maintainer through an agreed private channel rather than posting exploit details publicly. Include affected versions, impact, minimal reproduction on local fixtures and suggested mitigation. Never include unreviewed logs or sensitive data. This document does not promise a response deadline, ongoing support for all versions, or security certification.