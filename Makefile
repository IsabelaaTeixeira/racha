# Atalhos para as tarefas do dia a dia. Rode "make" sem argumentos para ver a lista.
.DEFAULT_GOAL := help
.PHONY: help db api web stack check check-backend check-frontend backup-test restore-check

help: ## Lista os comandos
	@grep -E '^[a-z-]+:.*## ' $(MAKEFILE_LIST) | awk -F':.*## ' '{printf "  make %-16s %s\n", $$1, $$2}'

db: ## Sobe só o Postgres de desenvolvimento (porta 5433)
	docker compose up -d db

api: ## Roda a API com recarga automática (http://localhost:8000/api/health)
	cd backend && dotnet watch --project src/Racha.Api

web: ## Roda o frontend com recarga automática (http://localhost:5173)
	cd frontend && npm run dev

stack: ## Sobe tudo em containers, como em produção (http://localhost:8080)
	docker compose --profile stack up --build

check: check-backend check-frontend ## Roda as mesmas verificações do CI

check-backend: ## Formatação, análise (avisos viram erro), testes e auditoria do backend
	cd backend && dotnet restore --locked-mode && dotnet format --verify-no-changes --no-restore \
		&& dotnet build --no-restore && dotnet test --no-build

check-frontend: ## Lint, tipos, testes e build do frontend
	cd frontend && npm run lint && npm run typecheck && npm test && npm run build

backup-test: ## Testa a cópia de segurança e a restauração de ponta a ponta, sem nada de fora
	backup/test/end-to-end.sh

restore-check: ## O ensaio de 3 em 3 meses: abre a cópia mais nova num banco descartável
	backup/test/restore-check.sh
