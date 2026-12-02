## Запуск

```bash
docker compose --profile run build
docker compose up -d postgres rabbit history teacher-0 teacher-1 teacher-2 teacher-3 teacher-4 teacher-5
```

Проверка сервиса истории:

```bash
curl http://localhost:5001/health
```

## Запуск симуляции

пример:
```bash
docker compose --profile run run --rm \
  -e Student__Strategy=NoSkipStrategy \
  -e Student__SemesterDays=5 \
  -e Student__DelayMs=100 \
  -e Student__Mode=New \
  student
```

| Параметр | Назначение |
|---|---|
| `Student__Strategy` | Стратегия студента: `NoSkipStrategy` или `OneSkipStrategy` |
| `Student__SemesterDays` | Количество дней семестра |
| `Student__DelayMs` | Пауза между днями, в миллисекундах |
| `Student__Mode` | `New` == новая сессия; `Continue` == продолжение незавершённой сессии |

При продолжении надо задать то же значение `Student__SemesterDays`, что использовалось при создании сессии.

## Прочее

- Логи сервисов: `docker compose logs -f history` или `docker compose logs -f`.
- Health History Service: <http://localhost:5001/health>.
- Health сервисов преподавателей: `http://localhost:5100/health` … `http://localhost:5105/health`.
- Панель RabbitMQ: <http://localhost:15672> (логин и пароль по умолчанию: `guest` / `guest`).
- PostgreSQL доступен на `localhost:5432` (база `history`, пользователь и пароль `postgres`).
