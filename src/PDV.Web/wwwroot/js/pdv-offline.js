import {
    enfileirarVenda,
    listarAutorizacoesOffline,
    listarVendasPendentes,
    listarVendasSincronizadas,
    solicitarArmazenamentoPersistente,
    verificarArmazenamentoPersistente,
    obterSnapshot
} from "./offlineCatalogStore.js";

const elemento = id => document.getElementById(id);
const busca = elemento("busca-produtos");
const produtosContainer = elemento("produtos");
const carrinhoContainer = elemento("itens-carrinho");
const pagamentosContainer = elemento("pagamentos");
const terminalSelect = elemento("terminal");
const status = elemento("status");
const estadoArmazenamento = elemento("estado-armazenamento");
const botaoArmazenamento = elemento("solicitar-armazenamento");
const totalElemento = elemento("total-venda");
const limiteElemento = elemento("limites");
const formaPagamento = elemento("forma-pagamento");
const valorPagamento = elemento("valor-pagamento");
const valorRecebido = elemento("valor-recebido");
const botaoAdicionarPagamento = elemento("adicionar-pagamento");
const botaoFinalizar = elemento("finalizar-venda");

let terminais = [];
let contexto = null;
let carrinho = new Map();
let pagamentos = [];
let finalizando = false;
let limitesAtuais = { quantidadeUsada: 0, valorUsado: 0, vendas: [] };

function centavos(valor) {
    return Math.round(valor * 100);
}

function moeda(valor) {
    return new Intl.NumberFormat("pt-BR", {
        style: "currency",
        currency: "BRL"
    }).format(valor);
}

function normalizarBusca(valor) {
    return valor.normalize("NFD").replace(/\p{Diacritic}/gu, "").toLowerCase();
}

function subtotalItem(produto, quantidade) {
    return centavos(quantidade * produto.precoVenda);
}

function totalCarrinho() {
    return [...carrinho.values()].reduce(
        (total, item) => total + subtotalItem(item.produto, item.quantidade), 0);
}

function quantidadeValida(produto, quantidade) {
    if (!Number.isFinite(quantidade) || quantidade <= 0)
        return false;
    if (!produto.pesavel)
        return Number.isInteger(quantidade);
    const escala = 10 ** produto.precisaoQuantidade;
    return Math.abs(Math.round(quantidade * escala) / escala - quantidade) < 0.00000001;
}

function definirStatus(mensagem, erro = false) {
    status.textContent = mensagem;
    status.classList.toggle("alert-danger", erro);
    status.classList.toggle("alert-info", !erro);
}

function definirEstadoArmazenamento(mensagem, erro = false) {
    estadoArmazenamento.textContent = mensagem;
    estadoArmazenamento.classList.toggle("alerta-danger", erro);
    estadoArmazenamento.classList.toggle("alerta", erro);
}

function descreverEstadoArmazenamento(estado) {
    if (!estado.disponivel)
        return "Este navegador não oferece armazenamento persistente; os dados podem ser removidos automaticamente.";
    if (estado.persistente)
        return "O navegador não deverá remover esses dados automaticamente por falta de espaço. Isso não protege contra limpeza manual.";
    return "O armazenamento persistente ainda não foi concedido. Solicite-o antes de usar o modo offline.";
}

async function atualizarEstadoArmazenamento() {
    try {
        definirEstadoArmazenamento(
            descreverEstadoArmazenamento(await verificarArmazenamentoPersistente()));
    } catch (error) {
        definirEstadoArmazenamento(
            `Não foi possível verificar o armazenamento persistente: ${error.message}`, true);
    }
}

async function solicitarProtecaoArmazenamento() {
    botaoArmazenamento.disabled = true;
    try {
        const estado = await solicitarArmazenamentoPersistente();
        definirEstadoArmazenamento(descreverEstadoArmazenamento(estado), !estado.persistente);
    } catch (error) {
        definirEstadoArmazenamento(
            `Não foi possível solicitar armazenamento persistente: ${error.message}`, true);
    } finally {
        botaoArmazenamento.disabled = false;
    }
}

function obterTerminalSelecionado() {
    return terminais[Number(terminalSelect.value)] ?? null;
}

async function carregarTerminais() {
    const autorizacoes = await listarAutorizacoesOffline();
    const candidatas = [];
    for (const autorizacao of autorizacoes) {
        const snapshot = await obterSnapshot(autorizacao.scope);
        if (!snapshot ||
            snapshot.caixaId !== autorizacao.caixaId ||
            snapshot.filialId !== autorizacao.filialId ||
            snapshot.snapshotId !== autorizacao.snapshotId)
            continue;
        candidatas.push({ autorizacao, snapshot });
    }

    terminais = candidatas.sort((a, b) =>
        Date.parse(b.autorizacao.emitidaEmUtc) - Date.parse(a.autorizacao.emitidaEmUtc));
    terminalSelect.replaceChildren();
    for (const [indice, terminal] of terminais.entries()) {
        const option = document.createElement("option");
        option.value = String(indice);
        option.textContent = `Caixa ${terminal.autorizacao.caixaId.slice(0, 8)} · Filial ${terminal.autorizacao.filialId.slice(0, 8)}`;
        terminalSelect.append(option);
    }
    terminalSelect.disabled = terminais.length < 2;
    if (terminais.length === 0) {
        definirStatus("Não há catálogo e concessão offline válidos neste navegador. Conecte-se e prepare os dados pelo PDV.", true);
        elemento("area-venda").hidden = true;
        return;
    }

    elemento("area-venda").hidden = false;
    await selecionarTerminal();
}

async function selecionarTerminal() {
    const selecionado = obterTerminalSelecionado();
    if (!selecionado)
        return;

    contexto = selecionado;
    carrinho.clear();
    pagamentos = [];
    busca.value = "";
    valorPagamento.value = "";
    valorRecebido.value = "";
    await atualizarLimites();
    renderizarProdutos();
    renderizarCarrinho();
    renderizarPagamentos();

    const { autorizacao } = contexto;
    const expiracao = Date.parse(autorizacao.expiraEmUtc);
    if (expiracao <= Date.now()) {
        definirStatus(`A concessão offline expirou em ${new Date(expiracao).toLocaleString("pt-BR")}. Reconecte e prepare novamente.`, true);
    } else {
        definirStatus(`Modo local: caixa ${autorizacao.caixaId.slice(0, 8)}. Vendas registradas aqui ficam pendentes e ainda não são sincronizadas.`);
    }
}

function renderizarProdutos() {
    produtosContainer.replaceChildren();
    const termo = normalizarBusca(busca.value.trim());
    if (termo.length < 2) {
        produtosContainer.textContent = "Digite ao menos 2 caracteres para pesquisar no catálogo salvo.";
        return;
    }

    const encontrados = contexto.snapshot.produtos
        .filter(produto => (produto.precoVenda > 0 ||
                (produto.precoVenda === 0 && produto.cortesia)) &&
            produto.estoqueConfigurado && produto.disponivel &&
            typeof produto.concessaoProdutoOffline === "string" &&
            normalizarBusca(produto.descricao).includes(termo))
        .slice(0, 50);
    if (encontrados.length === 0) {
        produtosContainer.textContent = "Nenhum produto disponível com preço e prova do servidor no catálogo salvo.";
        return;
    }

    for (const produto of encontrados) {
        const linha = document.createElement("div");
        linha.className = "produto";
        const descricao = document.createElement("span");
        descricao.textContent = `${produto.descricao} (${produto.unidadeMedida}) · ${moeda(produto.precoVenda)}`;
        const adicionar = document.createElement("button");
        adicionar.type = "button";
        adicionar.className = "botao-secundario";
        adicionar.textContent = "Adicionar";
        adicionar.addEventListener("click", () => adicionarProduto(produto));
        linha.append(descricao, adicionar);
        produtosContainer.append(linha);
    }
}

function adicionarProduto(produto) {
    const atual = carrinho.get(produto.produtoId);
    const quantidade = (atual?.quantidade ?? 0) + 1;
    if (!quantidadeValida(produto, quantidade)) {
        definirStatus("A quantidade não é válida para a precisão configurada deste produto.", true);
        return;
    }
    carrinho.set(produto.produtoId, { produto, quantidade });
    renderizarCarrinho();
}

function renderizarCarrinho() {
    carrinhoContainer.replaceChildren();
    for (const [produtoId, item] of carrinho) {
        const linha = document.createElement("div");
        linha.className = "linha-carrinho";
        const descricao = document.createElement("span");
        descricao.textContent = `${item.produto.descricao} · ${moeda(subtotalItem(item.produto, item.quantidade) / 100)}`;

        const quantidade = document.createElement("input");
        quantidade.type = "number";
        quantidade.min = item.produto.pesavel
            ? String(10 ** -item.produto.precisaoQuantidade)
            : "1";
        quantidade.step = item.produto.pesavel
            ? String(10 ** -item.produto.precisaoQuantidade)
            : "1";
        quantidade.value = String(item.quantidade);
        quantidade.setAttribute("aria-label", `Quantidade de ${item.produto.descricao}`);
        quantidade.addEventListener("change", () => {
            const novaQuantidade = Number(quantidade.value);
            if (!quantidadeValida(item.produto, novaQuantidade)) {
                definirStatus("A quantidade informada não é válida.", true);
                quantidade.value = String(item.quantidade);
                return;
            }
            carrinho.set(produtoId, { ...item, quantidade: novaQuantidade });
            renderizarCarrinho();
        });

        const remover = document.createElement("button");
        remover.type = "button";
        remover.className = "botao-secundario";
        remover.textContent = "Remover";
        remover.addEventListener("click", () => {
            carrinho.delete(produtoId);
            renderizarCarrinho();
        });
        linha.append(descricao, quantidade, remover);
        carrinhoContainer.append(linha);
    }
    if (carrinho.size === 0)
        carrinhoContainer.textContent = "Nenhum item adicionado.";
    totalElemento.textContent = moeda(totalCarrinho() / 100);
    atualizarBotaoFinalizar();
}

async function atualizarLimites() {
    const autorizacao = contexto.autorizacao;
    const [pendentes, sincronizadas] = await Promise.all([
        listarVendasPendentes(autorizacao.scope),
        listarVendasSincronizadas(autorizacao.scope)
    ]);
    const usadas = [...pendentes, ...sincronizadas]
        .filter(venda => venda.operacaoId === autorizacao.operacaoId);
    const quantidadeUsada = usadas.length;
    const valorUsado = usadas.reduce((total, venda) => total + centavos(venda.total), 0);
    limitesAtuais = { quantidadeUsada, valorUsado, vendas: usadas };
    const excecao = obterExcecaoGerencialDisponivel();
    const excecaoUsada = autorizacao.autorizacaoGerencialOffline &&
        usadas.some(venda =>
            venda.autorizacaoGerencialOfflineId === autorizacao.autorizacaoGerencialOffline.id);
    limiteElemento.textContent =
        `Limite desta concessão: ${quantidadeUsada}/${autorizacao.limiteVendas} vendas e ` +
        `${moeda(valorUsado / 100)} de ${moeda(autorizacao.limiteValorTotal)} utilizados.` +
        (excecao
            ? " Exceção gerencial disponível: mais 1 venda de até R$ 500."
            : excecaoUsada
                ? " A exceção gerencial desta operação já foi utilizada."
                : "");
    atualizarBotaoFinalizar();
    return { quantidadeUsada, valorUsado };
}

function obterExcecaoGerencialDisponivel() {
    const autorizacao = contexto?.autorizacao;
    const excecao = autorizacao?.autorizacaoGerencialOffline;
    if (!excecao ||
        excecao.autorizacaoOfflineId !== autorizacao.id ||
        Date.parse(excecao.expiraEmUtc) <= Date.now() ||
        Date.parse(excecao.emitidaEmUtc) > Date.now() ||
        limitesAtuais.vendas.some(venda =>
            venda.autorizacaoGerencialOfflineId === excecao.id))
        return null;
    return excecao;
}

function excedeLimiteNormal(total) {
    const autorizacao = contexto.autorizacao;
    return limitesAtuais.quantidadeUsada + 1 > autorizacao.limiteVendas ||
        limitesAtuais.valorUsado + total > centavos(autorizacao.limiteValorTotal);
}

function atualizarBotaoFinalizar() {
    if (!contexto || finalizando) {
        botaoFinalizar.disabled = true;
        return;
    }
    const autorizacao = contexto.autorizacao;
    const valor = totalCarrinho();
    const pagamentoTotal = pagamentos.reduce((total, pagamento) => total + centavos(pagamento.valor), 0);
    const expirou = Date.parse(autorizacao.expiraEmUtc) <= Date.now();
    const excede = excedeLimiteNormal(valor);
    const excecao = obterExcecaoGerencialDisponivel();
    const excecaoDisponivel = excecao !== null &&
        valor <= centavos(excecao.limiteValorAdicional) &&
        limitesAtuais.quantidadeUsada < autorizacao.limiteVendas + 1 &&
        limitesAtuais.valorUsado + valor <=
            centavos(autorizacao.limiteValorTotal + excecao.limiteValorAdicional);
    botaoFinalizar.disabled = expirou || valor <= 0 ||
        limitesAtuais.quantidadeUsada >= autorizacao.limiteVendas + 1 ||
        limitesAtuais.valorUsado + valor >
            centavos(autorizacao.limiteValorTotal + 500) ||
        (excede && !excecaoDisponivel) ||
        pagamentoTotal !== valor ||
        pagamentos.length === 0;
}

function atualizarFormasPagamento() {
    const usadas = new Set(pagamentos.map(pagamento => pagamento.forma));
    for (const option of formaPagamento.options)
        option.disabled = usadas.has(Number(option.value)) ||
            (!contexto.autorizacao.permitePagamentoDividido && pagamentos.length > 0);
    const selecionada = formaPagamento.selectedOptions[0];
    if (selecionada?.disabled) {
        const proxima = [...formaPagamento.options].find(option => !option.disabled);
        if (proxima)
            formaPagamento.value = proxima.value;
    }
    const forma = Number(formaPagamento.value);
    const exigeRecebido = forma === 1 ? contexto.autorizacao.exigeRecebidoDinheiro :
        forma === 3 ? contexto.autorizacao.exigeRecebidoCredito :
            contexto.autorizacao.exigeRecebidoDebito;
    const dinheiro = forma === 1;
    elemento("recebido-container").hidden = !dinheiro && !exigeRecebido;
    elemento("valor-recebido-label").textContent = dinheiro
        ? "Valor recebido (opcional)"
        : "Valor confirmado no terminal";
    botaoAdicionarPagamento.disabled = [...formaPagamento.options].every(option => option.disabled) ||
        (!contexto.autorizacao.permitePagamentoDividido && pagamentos.length > 0);
}

function renderizarPagamentos() {
    pagamentosContainer.replaceChildren();
    for (const pagamento of pagamentos) {
        const linha = document.createElement("div");
        linha.className = "linha-pagamento";
        const descricao = document.createElement("span");
        const nomeForma = pagamento.forma === 1 ? "Dinheiro" :
            pagamento.forma === 3 ? "Cartão de crédito" : "Cartão de débito";
        descricao.textContent = `${nomeForma}: ${moeda(pagamento.valor)}`;
        const remover = document.createElement("button");
        remover.type = "button";
        remover.className = "botao-secundario";
        remover.textContent = "Remover";
        remover.addEventListener("click", () => {
            pagamentos = pagamentos.filter(item => item !== pagamento);
            renderizarPagamentos();
        });
        linha.append(descricao, remover);
        pagamentosContainer.append(linha);
    }
    atualizarFormasPagamento();
    atualizarBotaoFinalizar();
}

function adicionarPagamento() {
    const forma = Number(formaPagamento.value);
    const valor = Number(valorPagamento.value);
    const recebidoObrigatorio = forma === 1 ? contexto.autorizacao.exigeRecebidoDinheiro :
        forma === 3 ? contexto.autorizacao.exigeRecebidoCredito :
            contexto.autorizacao.exigeRecebidoDebito;
    const recebido = (forma === 1 || recebidoObrigatorio) && valorRecebido.value !== ""
        ? Number(valorRecebido.value)
        : null;
    if (![1, 3, 4].includes(forma) || !Number.isFinite(valor) || centavos(valor) <= 0 ||
        pagamentos.some(pagamento => pagamento.forma === forma) ||
        (recebidoObrigatorio && recebido === null) ||
        (recebido !== null && (!Number.isFinite(recebido) || centavos(recebido) < centavos(valor) ||
            (forma !== 1 && centavos(recebido) !== centavos(valor)))) ||
        (!contexto.autorizacao.permitePagamentoDividido && pagamentos.length > 0)) {
        definirStatus("Informe uma forma de pagamento permitida e um valor recebido válido.", true);
        return;
    }
    pagamentos.push({ forma, valor: centavos(valor) / 100, valorRecebido: recebido });
    valorPagamento.value = "";
    valorRecebido.value = "";
    renderizarPagamentos();
}

async function finalizarVenda() {
    if (finalizando)
        return;
    finalizando = true;
    atualizarBotaoFinalizar();
    try {
        const { autorizacao } = contexto;
        if (Date.parse(autorizacao.expiraEmUtc) <= Date.now()) {
            definirStatus("A concessão offline expirou. Reconecte-se antes de registrar outra venda.", true);
            return;
        }

        const { quantidadeUsada, valorUsado } = await atualizarLimites();
        const total = totalCarrinho();
        const excedeLimite = quantidadeUsada + 1 > autorizacao.limiteVendas ||
            valorUsado + total > centavos(autorizacao.limiteValorTotal);
        const excecaoGerencial = excedeLimite ? obterExcecaoGerencialDisponivel() : null;
        if (quantidadeUsada >= autorizacao.limiteVendas + 1 ||
            valorUsado + total > centavos(autorizacao.limiteValorTotal + 500) ||
            (excedeLimite &&
                (!excecaoGerencial || total > centavos(excecaoGerencial.limiteValorAdicional)))) {
            definirStatus("A concessão atingiu o limite de quantidade ou valor. Reconecte-se para renovar a autorização.", true);
            return;
        }
        if (carrinho.size === 0 || total <= 0 ||
            pagamentos.reduce((soma, pagamento) => soma + centavos(pagamento.valor), 0) !== total) {
            definirStatus("O total dos pagamentos deve corresponder ao total dos itens.", true);
            return;
        }

        const venda = {
            id: crypto.randomUUID(),
            scope: autorizacao.scope,
            snapshotId: contexto.snapshot.snapshotId,
            empresaId: autorizacao.empresaId,
            filialId: autorizacao.filialId,
            caixaId: autorizacao.caixaId,
            operacaoId: autorizacao.operacaoId,
            operadorId: autorizacao.operadorId,
            criadaEmUtc: new Date().toISOString(),
            itens: [...carrinho.values()].map(({ produto, quantidade }) => ({
                produtoId: produto.produtoId,
                descricao: produto.descricao,
                unidadeMedida: produto.unidadeMedida,
                pesavel: produto.pesavel,
                precisaoQuantidade: produto.precisaoQuantidade,
                cortesia: produto.cortesia,
                quantidade,
                precoUnitario: produto.precoVenda,
                subtotal: subtotalItem(produto, quantidade) / 100,
                concessaoProdutoOffline: produto.concessaoProdutoOffline
            })),
            pagamentos: pagamentos.map(pagamento => ({
                ...pagamento,
                valorRecebido: pagamento.valorRecebido
            })),
            total: total / 100,
            autorizacaoOfflineId: autorizacao.id,
            concessaoProtegida: autorizacao.concessaoProtegida,
            autorizacaoGerencialOfflineId: excedeLimite ? excecaoGerencial.id : null,
            concessaoGerencialOfflineProtegida: excedeLimite
                ? excecaoGerencial.concessaoProtegida
                : null
        };

        const inserida = await enfileirarVenda(venda);
        if (!inserida) {
            definirStatus("Esta venda já está na fila local; não foi criada uma duplicata.", true);
            return;
        }
        carrinho.clear();
        pagamentos = [];
        renderizarCarrinho();
        renderizarPagamentos();
        await atualizarLimites();
        definirStatus(`Venda ${venda.id.slice(0, 8)} salva neste dispositivo. Ela permanece pendente; ainda não foi enviada ao servidor.` +
            (excedeLimite ? " A exceção gerencial autorizada foi utilizada." : ""));
    } catch (error) {
        definirStatus(`Não foi possível registrar a venda localmente: ${error.message}`, true);
    } finally {
        finalizando = false;
        atualizarBotaoFinalizar();
    }
}

busca.addEventListener("input", renderizarProdutos);
terminalSelect.addEventListener("change", selecionarTerminal);
formaPagamento.addEventListener("change", atualizarFormasPagamento);
botaoAdicionarPagamento.addEventListener("click", adicionarPagamento);
botaoFinalizar.addEventListener("click", finalizarVenda);
botaoArmazenamento.addEventListener("click", solicitarProtecaoArmazenamento);

void atualizarEstadoArmazenamento();
try {
    await carregarTerminais();
} catch (error) {
    definirStatus(`Não foi possível carregar o catálogo ou a concessão local: ${error.message}`, true);
    elemento("area-venda").hidden = true;
}
