// O Caddy da imagem do site, compilado aqui com os mesmos módulos da versão oficial
// (modules/standard). O binário oficial demora a sair com as correções do Go e das
// bibliotecas; compilando, a versão do Go vem da imagem de build (frontend/Dockerfile) e as
// bibliotecas ficam fixadas no go.mod e conferidas pelo go.sum.
//
// golang.org/x/net e github.com/klauspost/compress estão acima das versões que o Caddy pede,
// por falhas de segurança já corrigidas nelas. Quando uma versão nova do Caddy passar a pedir
// essas versões (ou mais novas), elas deixam de ser exceção sozinhas.
package main

import (
	caddycmd "github.com/caddyserver/caddy/v2/cmd"

	_ "github.com/caddyserver/caddy/v2/modules/standard"
)

func main() {
	caddycmd.Main()
}
