const DATABASE_NAME = "pdv-offline";
const DATABASE_VERSION = 4;
const METADATA_STORE = "catalogMetadata";
const PRODUCTS_STORE = "catalogProducts";
const PENDING_SALES_STORE = "pendingSales";
const SYNCED_SALES_STORE = "syncedSales";
const OFFLINE_AUTHORIZATIONS_STORE = "offlineAuthorizations";

function openDatabase() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open(DATABASE_NAME, DATABASE_VERSION);
        request.onupgradeneeded = () => {
            const database = request.result;
            if (!database.objectStoreNames.contains(METADATA_STORE))
                database.createObjectStore(METADATA_STORE, { keyPath: "scope" });
            if (!database.objectStoreNames.contains(PRODUCTS_STORE)) {
                const products = database.createObjectStore(PRODUCTS_STORE, { keyPath: "key" });
                products.createIndex("scope", "scope");
                products.createIndex("scopeSnapshot", ["scope", "snapshotId"]);
            }
            const pendingSales = database.objectStoreNames.contains(PENDING_SALES_STORE)
                ? request.transaction.objectStore(PENDING_SALES_STORE)
                : database.createObjectStore(PENDING_SALES_STORE, { keyPath: "id" });
            if (!pendingSales.indexNames.contains("scope"))
                pendingSales.createIndex("scope", "scope");
            if (!pendingSales.indexNames.contains("filialId"))
                pendingSales.createIndex("filialId", "filialId");
            if (!database.objectStoreNames.contains(SYNCED_SALES_STORE)) {
                const syncedSales = database.createObjectStore(SYNCED_SALES_STORE, { keyPath: "id" });
                syncedSales.createIndex("scope", "scope");
            }
            if (!database.objectStoreNames.contains(OFFLINE_AUTHORIZATIONS_STORE))
                database.createObjectStore(OFFLINE_AUTHORIZATIONS_STORE, { keyPath: "scope" });
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
        request.onblocked = () => reject(new Error("O armazenamento do catálogo está bloqueado por outra aba."));
    });
}

export async function verificarArmazenamentoPersistente() {
    const storage = globalThis.navigator?.storage;
    if (!storage || typeof storage.persisted !== "function" ||
        typeof storage.persist !== "function")
        return { disponivel: false, persistente: false };

    return { disponivel: true, persistente: await storage.persisted() };
}

export async function solicitarArmazenamentoPersistente() {
    const estado = await verificarArmazenamentoPersistente();
    if (!estado.disponivel || estado.persistente)
        return estado;

    return {
        disponivel: true,
        persistente: await globalThis.navigator.storage.persist()
    };
}

function normalizeOfflineAuthorization(scope, authorization) {
    const allowedFields = new Set([
        "id", "empresaId", "filialId", "caixaId", "operacaoId", "operadorId", "snapshotId",
        "emitidaEmUtc", "expiraEmUtc", "limiteVendas", "limiteValorTotal",
        "formasPagamento", "permitePagamentoDividido", "exigeRecebidoDinheiro",
        "exigeRecebidoCredito", "exigeRecebidoDebito", "concessaoProtegida",
        "autorizacaoGerencialOffline"
    ]);
    if (typeof scope !== "string" || !scope ||
        !authorization || typeof authorization !== "object" || Array.isArray(authorization) ||
        Object.keys(authorization).some(field => !allowedFields.has(field)) ||
        !guidString(authorization.id) || !guidString(authorization.empresaId) ||
        !guidString(authorization.filialId) || !guidString(authorization.caixaId) ||
        !guidString(authorization.operacaoId) || !guidString(authorization.operadorId) ||
        !guidString(authorization.snapshotId) ||
        typeof authorization.emitidaEmUtc !== "string" ||
        typeof authorization.expiraEmUtc !== "string" ||
        !Number.isFinite(Date.parse(authorization.emitidaEmUtc)) ||
        !Number.isFinite(Date.parse(authorization.expiraEmUtc)) ||
        Date.parse(authorization.expiraEmUtc) <= Date.parse(authorization.emitidaEmUtc) ||
        Date.parse(authorization.expiraEmUtc) - Date.parse(authorization.emitidaEmUtc) !== 8 * 60 * 60 * 1000 ||
        authorization.limiteVendas !== 20 ||
        authorization.limiteValorTotal !== 2000 ||
        !Array.isArray(authorization.formasPagamento) ||
        JSON.stringify(authorization.formasPagamento) !== JSON.stringify([1, 3, 4]) ||
        ["permitePagamentoDividido", "exigeRecebidoDinheiro",
            "exigeRecebidoCredito", "exigeRecebidoDebito"].some(field =>
            authorization[field] !== undefined && typeof authorization[field] !== "boolean") ||
        typeof authorization.concessaoProtegida !== "string" ||
        !authorization.concessaoProtegida || authorization.concessaoProtegida.length > 8192)
        throw new TypeError("A concessão offline é inválida.");

    return {
        ...authorization,
        permitePagamentoDividido: authorization.permitePagamentoDividido ?? false,
        exigeRecebidoDinheiro: authorization.exigeRecebidoDinheiro ?? false,
        exigeRecebidoCredito: authorization.exigeRecebidoCredito ?? false,
        exigeRecebidoDebito: authorization.exigeRecebidoDebito ?? false,
        autorizacaoGerencialOffline: normalizeManagerAuthorization(
            authorization.autorizacaoGerencialOffline, authorization),
        scope
    };
}

function normalizeManagerAuthorization(grant, authorization) {
    if (grant == null)
        return null;
    const allowedFields = new Set([
        "id", "autorizacaoOfflineId", "autorizadorId", "emitidaEmUtc", "expiraEmUtc",
        "limiteVendasAdicionais", "limiteValorAdicional", "concessaoProtegida"
    ]);
    if (typeof grant !== "object" || Array.isArray(grant) ||
        Object.keys(grant).some(field => !allowedFields.has(field)))
        throw new TypeError("A autorização gerencial offline é inválida.");
    const emitidaEm = Date.parse(grant.emitidaEmUtc);
    const expiraEm = Date.parse(grant.expiraEmUtc);
    if (!guidString(grant.id) || !guidString(grant.autorizacaoOfflineId) ||
        grant.autorizacaoOfflineId !== authorization.id ||
        !guidString(grant.autorizadorId) ||
        !Number.isFinite(emitidaEm) || !Number.isFinite(expiraEm) ||
        emitidaEm < Date.parse(authorization.emitidaEmUtc) ||
        expiraEm <= emitidaEm ||
        expiraEm > Date.parse(authorization.expiraEmUtc) ||
        expiraEm - emitidaEm > 8 * 60 * 60 * 1000 ||
        grant.limiteVendasAdicionais !== 1 ||
        grant.limiteValorAdicional !== 500 ||
        typeof grant.concessaoProtegida !== "string" ||
        !grant.concessaoProtegida || grant.concessaoProtegida.length > 8192)
        throw new TypeError("A autorização gerencial offline é inválida.");
    return grant;
}

export async function salvarAutorizacaoOffline(scope, authorization) {
    const normalized = normalizeOfflineAuthorization(scope, authorization);
    const database = await openDatabase();
    try {
        const transaction = database.transaction(OFFLINE_AUTHORIZATIONS_STORE, "readwrite");
        transaction.objectStore(OFFLINE_AUTHORIZATIONS_STORE).put(normalized);
        await transactionComplete(transaction);
    } finally {
        database.close();
    }
}

export async function salvarAutorizacaoGerencialOffline(scope, grant) {
    if (typeof scope !== "string" || !scope)
        throw new TypeError("O escopo da concessão offline é inválido.");
    const database = await openDatabase();
    try {
        const transaction = database.transaction(OFFLINE_AUTHORIZATIONS_STORE, "readwrite");
        const complete = transactionComplete(transaction);
        const store = transaction.objectStore(OFFLINE_AUTHORIZATIONS_STORE);
        const existing = store.get(scope);
        let failure;
        existing.onsuccess = () => {
            if (!existing.result) {
                failure = new Error("Prepare primeiro uma concessão offline para este caixa.");
                transaction.abort();
                return;
            }
            const { scope: storedScope, ...payload } = existing.result;
            try {
                const normalized = normalizeOfflineAuthorization(storedScope, {
                    ...payload,
                    autorizacaoGerencialOffline: grant
                });
                store.put(normalized);
            } catch (error) {
                failure = error;
                transaction.abort();
            }
        };
        try {
            await complete;
        } catch (error) {
            if (failure)
                throw failure;
            throw error;
        }
    } finally {
        database.close();
    }
}

export async function obterAutorizacaoOffline(scope) {
    if (typeof scope !== "string" || !scope)
        throw new TypeError("O escopo da concessão offline é inválido.");

    const database = await openDatabase();
    try {
        const transaction = database.transaction(OFFLINE_AUTHORIZATIONS_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const request = transaction.objectStore(OFFLINE_AUTHORIZATIONS_STORE).get(scope);
        const authorization = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result ?? null);
            request.onerror = () => reject(request.error);
        });
        await complete;
        if (authorization === null || !guidString(authorization.snapshotId))
            return null;

        const { scope: storedScope, ...payload } = authorization;
        return normalizeOfflineAuthorization(storedScope, payload);
    } finally {
        database.close();
    }
}

export async function listarAutorizacoesOffline() {
    const database = await openDatabase();
    try {
        const transaction = database.transaction(OFFLINE_AUTHORIZATIONS_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const request = transaction.objectStore(OFFLINE_AUTHORIZATIONS_STORE).getAll();
        const authorizations = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        await complete;
        return authorizations
            .filter(authorization => guidString(authorization.snapshotId))
            .map(({ scope, ...authorization }) =>
            normalizeOfflineAuthorization(scope, authorization));
    } finally {
        database.close();
    }
}

function guidString(value) {
    if (typeof value !== "string" ||
        !/^[0-9a-f]{8}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{12}$/i.test(value))
        return false;
    return /[1-9a-f]/i.test(value.replaceAll("-", ""));
}

function normalizePendingSale(sale) {
    if (!sale || typeof sale !== "object" || Array.isArray(sale))
        throw new TypeError("A venda offline precisa ser um objeto.");

    const allowedFields = new Set([
        "id", "scope", "snapshotId", "empresaId", "filialId", "caixaId", "operacaoId", "operadorId",
        "criadaEmUtc", "itens", "pagamentos", "total", "autorizacaoOfflineId", "concessaoProtegida",
        "autorizacaoGerencialOfflineId", "concessaoGerencialOfflineProtegida"
    ]);
    if (Object.keys(sale).some(field => !allowedFields.has(field)))
        throw new TypeError("A venda offline contém campos não permitidos.");
    if (!guidString(sale.id) || !guidString(sale.snapshotId) ||
        !guidString(sale.empresaId) || !guidString(sale.filialId) ||
        !guidString(sale.caixaId) || !guidString(sale.operacaoId) ||
        !guidString(sale.operadorId) || typeof sale.scope !== "string" || !sale.scope ||
        typeof sale.criadaEmUtc !== "string" || !Number.isFinite(Date.parse(sale.criadaEmUtc)))
        throw new TypeError("Os identificadores ou a data da venda offline são inválidos.");
    const temAutorizacao = sale.autorizacaoOfflineId != null;
    if (temAutorizacao !== (typeof sale.concessaoProtegida === "string" && sale.concessaoProtegida.length > 0) ||
        (temAutorizacao && (!guidString(sale.autorizacaoOfflineId) || sale.concessaoProtegida.length > 8192)))
        throw new TypeError("A concessão protegida vinculada à venda offline é inválida.");
    const temExcecaoGerencial = sale.autorizacaoGerencialOfflineId != null;
    if (temExcecaoGerencial !==
        (typeof sale.concessaoGerencialOfflineProtegida === "string" &&
            sale.concessaoGerencialOfflineProtegida.length > 0) ||
        (temExcecaoGerencial &&
            (!guidString(sale.autorizacaoGerencialOfflineId) ||
                sale.concessaoGerencialOfflineProtegida.length > 8192)))
        throw new TypeError("A autorização gerencial vinculada à venda offline é inválida.");
    if (!Array.isArray(sale.itens) || sale.itens.length === 0 ||
        !Array.isArray(sale.pagamentos) || sale.pagamentos.length === 0 ||
        !Number.isFinite(sale.total) || sale.total <= 0)
        throw new TypeError("A venda offline precisa conter itens, pagamentos e total válidos.");

    const itens = sale.itens.map(item => {
        if (!item || !guidString(item.produtoId) ||
            typeof item.descricao !== "string" || item.descricao.length > 200 ||
            typeof item.unidadeMedida !== "string" || item.unidadeMedida.length > 30 ||
            typeof item.pesavel !== "boolean" ||
            !Number.isInteger(item.precisaoQuantidade) ||
            item.precisaoQuantidade < 0 || item.precisaoQuantidade > 6 ||
            typeof item.cortesia !== "boolean" ||
            !Number.isFinite(item.quantidade) || item.quantidade <= 0 ||
            !Number.isFinite(item.precoUnitario) || item.precoUnitario < 0 ||
            !Number.isFinite(item.subtotal) || item.subtotal < 0 ||
            (temAutorizacao && (typeof item.concessaoProdutoOffline !== "string" ||
                !item.concessaoProdutoOffline || item.concessaoProdutoOffline.length > 8192)))
            throw new TypeError("A venda offline contém um item inválido.");
        const quantidadeValida = item.pesavel
            ? Math.abs(Math.round(item.quantidade * 10 ** item.precisaoQuantidade) /
                10 ** item.precisaoQuantidade - item.quantidade) < 0.00000001
            : Number.isInteger(item.quantidade);
        const subtotalCalculado = Math.round(item.quantidade * item.precoUnitario * 100) / 100;
        if (!quantidadeValida ||
            Math.round(subtotalCalculado * 100) !== Math.round(item.subtotal * 100))
            throw new TypeError("A quantidade ou o subtotal do item offline é inválido.");
        return {
            produtoId: item.produtoId,
            descricao: item.descricao,
            unidadeMedida: item.unidadeMedida,
            pesavel: item.pesavel,
            precisaoQuantidade: item.precisaoQuantidade,
            cortesia: item.cortesia,
            quantidade: item.quantidade,
            precoUnitario: item.precoUnitario,
            subtotal: item.subtotal,
            concessaoProdutoOffline: item.concessaoProdutoOffline ?? null
        };
    });

    const formasPagamento = new Set();
    const pagamentos = sale.pagamentos.map(pagamento => {
        if (!pagamento || ![1, 3, 4].includes(pagamento.forma) ||
            !Number.isFinite(pagamento.valor) || pagamento.valor <= 0 ||
            (pagamento.valorRecebido !== null &&
                (!Number.isFinite(pagamento.valorRecebido) || pagamento.valorRecebido < pagamento.valor ||
                    (pagamento.forma !== 1 && pagamento.valorRecebido !== pagamento.valor))) ||
            formasPagamento.has(pagamento.forma))
            throw new TypeError("A venda offline contém uma forma de pagamento não permitida ou inválida.");
        formasPagamento.add(pagamento.forma);
        return {
            forma: pagamento.forma,
            valor: pagamento.valor,
            valorRecebido: pagamento.valorRecebido
        };
    });

    const totalItens = itens.reduce((total, item) => total + item.subtotal, 0);
    const totalPagamentos = pagamentos.reduce((total, pagamento) => total + pagamento.valor, 0);
    if (Math.round(totalItens * 100) !== Math.round(sale.total * 100) ||
        Math.round(totalPagamentos * 100) !== Math.round(sale.total * 100))
        throw new TypeError("O total da venda offline não confere com itens e pagamentos.");

    return {
        id: sale.id,
        scope: sale.scope,
        snapshotId: sale.snapshotId,
        empresaId: sale.empresaId,
        filialId: sale.filialId,
        caixaId: sale.caixaId,
        operacaoId: sale.operacaoId,
        operadorId: sale.operadorId,
        criadaEmUtc: sale.criadaEmUtc,
        itens,
        pagamentos,
        total: sale.total,
        autorizacaoOfflineId: sale.autorizacaoOfflineId ?? null,
        concessaoProtegida: sale.concessaoProtegida ?? null,
        autorizacaoGerencialOfflineId: sale.autorizacaoGerencialOfflineId ?? null,
        concessaoGerencialOfflineProtegida: sale.concessaoGerencialOfflineProtegida ?? null
    };
}

function salePayload(sale) {
    return {
        id: sale.id,
        scope: sale.scope,
        snapshotId: sale.snapshotId,
        empresaId: sale.empresaId,
        filialId: sale.filialId,
        caixaId: sale.caixaId,
        operacaoId: sale.operacaoId,
        operadorId: sale.operadorId,
        criadaEmUtc: sale.criadaEmUtc,
        itens: sale.itens,
        pagamentos: sale.pagamentos,
        total: sale.total,
        autorizacaoOfflineId: sale.autorizacaoOfflineId ?? null,
        concessaoProtegida: sale.concessaoProtegida ?? null,
        autorizacaoGerencialOfflineId: sale.autorizacaoGerencialOfflineId ?? null,
        concessaoGerencialOfflineProtegida: sale.concessaoGerencialOfflineProtegida ?? null
    };
}

function sameSale(left, right) {
    return JSON.stringify(normalizePendingSale(salePayload(left))) === JSON.stringify(right);
}

function validarLimitesDaFila(venda, existentes) {
    const usadas = existentes.filter(item => item.operacaoId === venda.operacaoId);
    if (usadas.some(item => !Number.isFinite(item.total) || item.total <= 0))
        throw new Error("A fila contém uma venda com total inválido; não foi possível validar os limites.");
    const quantidadeUsada = usadas.length;
    const valorUsado = usadas.reduce((total, item) => total + Math.round(item.total * 100), 0);
    const excedeLimiteNormal =
        quantidadeUsada + 1 > 20 || valorUsado + Math.round(venda.total * 100) > 200000;
    if (quantidadeUsada >= 21 ||
        valorUsado + Math.round(venda.total * 100) > 250000)
        throw new Error("A operação atingiu o limite offline, incluindo a venda adicional autorizada.");

    if (venda.autorizacaoGerencialOfflineId != null) {
        if (!excedeLimiteNormal ||
            Math.round(venda.total * 100) > 50000 ||
            usadas.some(item => item.autorizacaoGerencialOfflineId != null))
            throw new Error("A exceção gerencial só autoriza uma venda adicional de até R$ 500 por operação.");
    } else if (excedeLimiteNormal) {
        throw new Error("O limite offline normal foi atingido; uma autorização gerencial válida é necessária.");
    }
}

export async function enfileirarVenda(sale) {
    const normalized = normalizePendingSale(sale);
    const database = await openDatabase();
    try {
        const transaction = database.transaction([PENDING_SALES_STORE, SYNCED_SALES_STORE], "readwrite");
        const complete = transactionComplete(transaction);
        const pendingStore = transaction.objectStore(PENDING_SALES_STORE);
        const syncedStore = transaction.objectStore(SYNCED_SALES_STORE);
        const existing = pendingStore.get(normalized.id);
        let inserted = false;
        let conflict;
        existing.onsuccess = () => {
            if (existing.result) {
                if (!sameSale(existing.result, normalized)) {
                    conflict = new Error("O identificador da venda offline já está associado a outros dados.");
                    transaction.abort();
                }
                return;
            }
            const synced = syncedStore.get(normalized.id);
            synced.onsuccess = () => {
                if (synced.result) {
                    if (!sameSale(synced.result, normalized)) {
                        conflict = new Error("O identificador da venda offline já foi sincronizado com outros dados.");
                        transaction.abort();
                    }
                    return;
                }
                const pendentes = pendingStore.index("scope").getAll(normalized.scope);
                const sincronizadas = syncedStore.index("scope").getAll(normalized.scope);
                let resultadosLidos = 0;
                let vendasExistentes = [];
                const incluirVendas = event => {
                    vendasExistentes = [...vendasExistentes, ...event.target.result];
                    resultadosLidos++;
                    if (resultadosLidos !== 2)
                        return;
                    try {
                        validarLimitesDaFila(normalized, vendasExistentes);
                        pendingStore.add(normalized);
                        inserted = true;
                    } catch (error) {
                        conflict = error;
                        transaction.abort();
                    }
                };
                pendentes.onsuccess = incluirVendas;
                sincronizadas.onsuccess = incluirVendas;
            };
        };
        try {
            await complete;
        } catch (error) {
            if (conflict)
                throw conflict;
            throw error;
        }
        return inserted;
    } finally {
        database.close();
    }
}

export async function listarVendasPendentes(scope) {
    const database = await openDatabase();
    try {
        const transaction = database.transaction(PENDING_SALES_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const request = transaction.objectStore(PENDING_SALES_STORE).index("scope").getAll(scope);
        const sales = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        await complete;
        return sales.sort((left, right) => left.criadaEmUtc.localeCompare(right.criadaEmUtc));
    } finally {
        database.close();
    }
}

export async function listarVendasPendentesFilial(filialId) {
    if (!guidString(filialId))
        throw new TypeError("A filial para consulta das vendas pendentes é inválida.");

    const database = await openDatabase();
    try {
        const transaction = database.transaction(PENDING_SALES_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const request = transaction.objectStore(PENDING_SALES_STORE)
            .index("filialId").getAll(filialId);
        const sales = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        await complete;
        return sales.map(normalizePendingSale)
            .sort((left, right) => left.criadaEmUtc.localeCompare(right.criadaEmUtc));
    } finally {
        database.close();
    }
}

export async function confirmarVendaSincronizada(saleId, serverSaleId, syncedAtUtc) {
    if (!guidString(saleId) || !guidString(serverSaleId) ||
        typeof syncedAtUtc !== "string" || !Number.isFinite(Date.parse(syncedAtUtc)))
        throw new TypeError("A confirmação da sincronização é inválida.");

    const database = await openDatabase();
    try {
        const transaction = database.transaction([PENDING_SALES_STORE, SYNCED_SALES_STORE], "readwrite");
        const complete = transactionComplete(transaction);
        const pendingStore = transaction.objectStore(PENDING_SALES_STORE);
        const syncedStore = transaction.objectStore(SYNCED_SALES_STORE);
        const pending = pendingStore.get(saleId);
        let conflict;
        pending.onsuccess = () => {
            if (!pending.result) {
                const synced = syncedStore.get(saleId);
                synced.onsuccess = () => {
                    if (synced.result?.serverSaleId !== serverSaleId) {
                        conflict = new Error("A venda pendente não foi encontrada para confirmação.");
                        transaction.abort();
                    }
                };
                return;
            }
            const synced = syncedStore.get(saleId);
            synced.onsuccess = () => {
                if (synced.result && synced.result.serverSaleId !== serverSaleId) {
                    conflict = new Error("A venda offline já foi associada a outra venda no servidor.");
                    transaction.abort();
                    return;
                }
                syncedStore.put({ ...pending.result, serverSaleId, sincronizadaEmUtc: syncedAtUtc });
                pendingStore.delete(saleId);
            };
        };
        try {
            await complete;
        } catch (error) {
            if (conflict)
                throw conflict;
            throw error;
        }
    } finally {
        database.close();
    }
}

export async function listarVendasSincronizadas(scope) {
    const database = await openDatabase();
    try {
        const transaction = database.transaction(SYNCED_SALES_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const request = transaction.objectStore(SYNCED_SALES_STORE).index("scope").getAll(scope);
        const sales = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        await complete;
        return sales.sort((left, right) => left.sincronizadaEmUtc.localeCompare(right.sincronizadaEmUtc));
    } finally {
        database.close();
    }
}

function transactionComplete(transaction) {
    return new Promise((resolve, reject) => {
        transaction.oncomplete = () => resolve();
        transaction.onerror = () => reject(transaction.error);
        transaction.onabort = () => reject(transaction.error ?? new Error("A gravação do catálogo foi interrompida."));
    });
}

function removeProductsExcept(products, scope, snapshotId) {
    const request = products.index("scope").openCursor(IDBKeyRange.only(scope));
    request.onsuccess = () => {
        const cursor = request.result;
        if (!cursor)
            return;
        if (cursor.value.snapshotId !== snapshotId)
            cursor.delete();
        cursor.continue();
    };
}

async function removeSnapshotIfCurrent(database, scope, snapshotId) {
    const transaction = database.transaction([METADATA_STORE, PRODUCTS_STORE], "readwrite");
    const complete = transactionComplete(transaction);
    const metadataStore = transaction.objectStore(METADATA_STORE);
    const request = metadataStore.get(scope);
    request.onsuccess = () => {
        if (request.result?.snapshotId !== snapshotId)
            return;
        metadataStore.delete(scope);
        const range = IDBKeyRange.only([scope, snapshotId]);
        const cursorRequest = transaction.objectStore(PRODUCTS_STORE)
            .index("scopeSnapshot").openCursor(range);
        cursorRequest.onsuccess = () => {
            const cursor = cursorRequest.result;
            if (!cursor)
                return;
            cursor.delete();
            cursor.continue();
        };
    };
    await complete;
}

export async function iniciarSnapshot(scope, snapshotId) {
    const database = await openDatabase();
    try {
        const transaction = database.transaction([METADATA_STORE, PRODUCTS_STORE], "readwrite");
        const metadata = transaction.objectStore(METADATA_STORE).get(scope);
        metadata.onsuccess = () => {
            const activeSnapshotId = metadata.result?.snapshotId;
            const request = transaction.objectStore(PRODUCTS_STORE).index("scope").openCursor(IDBKeyRange.only(scope));
            request.onsuccess = () => {
                const cursor = request.result;
                if (!cursor)
                    return;
                if (cursor.value.snapshotId !== activeSnapshotId)
                    cursor.delete();
                cursor.continue();
            };
        };
        await transactionComplete(transaction);
    } finally {
        database.close();
    }
}

export async function salvarPagina(scope, snapshotId, products) {
    if (!Array.isArray(products))
        throw new TypeError("A página do catálogo precisa ser uma lista.");
    const database = await openDatabase();
    try {
        const transaction = database.transaction(PRODUCTS_STORE, "readwrite");
        const store = transaction.objectStore(PRODUCTS_STORE);
        for (const product of products) {
            store.put({
                key: `${scope}:${snapshotId}:${product.produtoId}`,
                scope,
                snapshotId,
                produto: product
            });
        }
        await transactionComplete(transaction);
    } finally {
        database.close();
    }
}

export async function concluirSnapshot(scope, snapshotId, metadata) {
    const database = await openDatabase();
    try {
        const transaction = database.transaction([METADATA_STORE, PRODUCTS_STORE], "readwrite");
        const metadataStore = transaction.objectStore(METADATA_STORE);
        const productsStore = transaction.objectStore(PRODUCTS_STORE);
        metadataStore.put({ ...metadata, scope, snapshotId });
        removeProductsExcept(productsStore, scope, snapshotId);
        await transactionComplete(transaction);
    } finally {
        database.close();
    }
}

export async function obterMetadados(scope) {
    const database = await openDatabase();
    try {
        const transaction = database.transaction(METADATA_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const request = transaction.objectStore(METADATA_STORE).get(scope);
        const result = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result ?? null);
            request.onerror = () => reject(request.error);
        });
        await complete;
        return result;
    } finally {
        database.close();
    }
}

export async function obterSnapshot(scope) {
    const metadata = await obterMetadados(scope);
    if (!metadata)
        return null;

    const database = await openDatabase();
    try {
        const transaction = database.transaction(PRODUCTS_STORE, "readonly");
        const complete = transactionComplete(transaction);
        const range = IDBKeyRange.bound([scope, metadata.snapshotId], [scope, metadata.snapshotId]);
        const request = transaction.objectStore(PRODUCTS_STORE).index("scopeSnapshot").getAll(range);
        const products = await new Promise((resolve, reject) => {
            request.onsuccess = () => resolve(request.result.map(row => row.produto));
            request.onerror = () => reject(request.error);
        });
        await complete;
        const expiry = Date.parse(metadata.expiraEmUtc);
        if (!Number.isFinite(expiry) || expiry <= Date.now()) {
            await removeSnapshotIfCurrent(database, scope, metadata.snapshotId);
            return null;
        }
        return { ...metadata, produtos: products };
    } finally {
        database.close();
    }
}
