# ServiceFlow E2E (Playwright)

Run against a disposable Docker Compose environment:

```bash
docker compose up -d postgres rabbitmq onec-mock
docker compose --profile migrate run --build --rm migrate
docker compose up -d --build api frontend analytics
cd tests/e2e && npm install && npx playwright install chromium && npm test
```

Scenario: login -> create customer/asset/request -> dispatcher accepts and creates work order -> technician diagnosis -> estimate -> customer approval -> 1C mock reservation -> completion -> analytics dashboard.
