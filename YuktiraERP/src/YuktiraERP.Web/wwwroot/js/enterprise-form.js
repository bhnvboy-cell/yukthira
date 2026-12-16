/* ── YuktiraERP Enterprise Form Scripts ── */

/* ═══════════════════════════════════════════════════
   TAB SWITCHING
   ═══════════════════════════════════════════════════ */
document.addEventListener('DOMContentLoaded', function () {
    document.querySelectorAll('.ent-form-tabs').forEach(function (tabBar) {
        var wrapper = tabBar.closest('.ent-form-wrapper');
        if (!wrapper) return;

        tabBar.querySelectorAll('.ent-form-tab, .ent-tab').forEach(function (tab) {
            tab.addEventListener('click', function () {
                var target = this.dataset.tab;
                tabBar.querySelectorAll('.ent-form-tab, .ent-tab').forEach(function (t) { t.classList.remove('active'); });
                this.classList.add('active');
                wrapper.querySelectorAll('.ent-form-panel').forEach(function (p) {
                    p.classList.remove('active');
                    p.style.display = 'none';
                });
                var panel = wrapper.querySelector('.ent-form-panel[data-panel="' + target + '"]');
                if (panel) {
                    panel.classList.add('active');
                    panel.style.display = '';
                }
            });
        });
    });

    document.querySelectorAll('.ent-add-line-btn').forEach(function (btn) {
        btn.addEventListener('click', function () { addLineItem(this.dataset.target); });
    });

    recalcAllTotals();
});

/* ═══════════════════════════════════════════════════
   LINE ITEM MANAGEMENT
   ═══════════════════════════════════════════════════ */
function addLineItem(tableId) {
    var table = document.getElementById(tableId);
    if (!table) return;
    var tbody = table.querySelector('tbody');
    if (!tbody) return;
    var idx = tbody.querySelectorAll('tr').length;
    var tmpl = document.getElementById(tableId + '-template');
    if (!tmpl) return;
    var html = tmpl.innerHTML.replace(/\{INDEX\}/g, idx);
    tbody.insertAdjacentHTML('beforeend', html);
    recalcAllTotals();
}

function removeLineItem(btn) {
    var row = btn.closest('tr');
    if (row) {
        row.remove();
        reindexLineItems(row.closest('tbody'));
        recalcAllTotals();
    }
}

function reindexLineItems(tbody) {
    if (!tbody) return;
    var rows = tbody.querySelectorAll('tr');
    rows.forEach(function (row, i) {
        row.querySelectorAll('input, select, textarea').forEach(function (el) {
            if (el.name) el.name = el.name.replace(/\[\d+\]/, '[' + i + ']');
        });
    });
}

/* ═══════════════════════════════════════════════════
   AUTO-CALCULATION
   ═══════════════════════════════════════════════════ */
function recalcAllTotals() {
    document.querySelectorAll('.ent-line-items-table').forEach(function (table) {
        var tbody = table.querySelector('tbody');
        if (!tbody) return;
        var grandTotal = 0;
        var lineCount = 0;

        tbody.querySelectorAll('tr').forEach(function (row) {
            var qty = parseFloat(row.querySelector('.line-qty')?.value) || 0;
            var price = parseFloat(row.querySelector('.line-price')?.value) || 0;
            var discount = parseFloat(row.querySelector('.line-discount')?.value) || 0;
            var lineTotal = (qty * price) - discount;

            var totalCell = row.querySelector('.line-total');
            if (totalCell) totalCell.textContent = lineTotal.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });

            if (row.querySelector('.line-material')?.value) {
                grandTotal += lineTotal;
                lineCount++;
            }
        });

        var wrap = table.closest('.ent-line-items-wrap');
        if (wrap) {
            var countEl = wrap.querySelector('.line-count');
            if (countEl) countEl.textContent = lineCount;
            var totalEl = wrap.querySelector('.grand-total');
            if (totalEl) totalEl.textContent = grandTotal.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
        }

        var form = table.closest('form');
        if (form) {
            var totalInput = form.querySelector('input[name="Order.Amount"], input[name="Requisition.TotalAmount"], input[name="Order.TotalAmount"]');
            if (totalInput) totalInput.value = grandTotal.toFixed(2);
            var countInput = form.querySelector('input[name="Order.ItemCount"], input[name="Requisition.ItemCount"], input[name="Order.ItemCount"]');
            if (countInput) countInput.value = lineCount;
        }
    });
}

document.addEventListener('input', function (e) {
    if (e.target.matches('.line-qty, .line-price, .line-discount')) {
        recalcAllTotals();
    }
});

/* ═══════════════════════════════════════════════════
   UNIVERSAL SELECTION HINTS & AUTOCOMPLETE
   Attaches live datalist suggestions + selection hints
   to entity reference inputs across all forms & T-Codes.
   ═══════════════════════════════════════════════════ */
(function () {
    var lookupCache = {};
    var lookupRules = [
        { kind: 'materials',        re: /(materialcode|material_code|materialno|itemcode|^material$)/i, namePair: /(materialname|materialdesc|itemname)/i },
        { kind: 'vendors',          re: /(vendorcode|vendor_code|suppliercode|^vendor$|^supplier$)/i,   namePair: /(vendorname|suppliername)/i },
        { kind: 'customers',        re: /(customercode|customer_code|^customer$)/i,                     namePair: /(customername)/i },
        { kind: 'batches',          re: /(batchnumber|batchno|batch_no|^batch$)/i },
        { kind: 'lots',             re: /(inspectionlot|lotnumber|lot_number)/i },
        { kind: 'plans',            re: /(inspectionplanid|planid|plan_id)/i },
        { kind: 'storageLocations', re: /(storagelocation|storage_location|sloc)/i },
        { kind: 'costCenters',      re: /(costcenter|cost_center)/i },
        { kind: 'workCenters',      re: /(workcenter|work_center)/i },
        { kind: 'employees',        re: /(employeecode|inspector|assignedinspector|requestor|manager)/i },
        { kind: 'accounts',         re: /(accountcode|glaccount|gl_account)/i },
        { kind: 'purchaseOrders',   re: /(ponumber|purchaseorder|referenceorder)/i },
        { kind: 'salesOrders',      re: /(salesorder|sonumber)/i },
        { kind: 'plants',           re: /(^plant$|plantcode|plant_code)/i }
    ];

    function detectRule(input) {
        if (!input || input.tagName !== 'INPUT') return null;
        var type = (input.type || 'text').toLowerCase();
        if (type !== 'text' && type !== 'search' && type !== '') return null;
        if (input.readOnly || input.disabled || input.getAttribute('list')) return null;

        var explicit = input.getAttribute('data-lookup');
        if (explicit) {
            return lookupRules.find(function (r) { return r.kind.toLowerCase() === explicit.toLowerCase(); }) || { kind: explicit };
        }

        var token = (input.name || '') + ' ' + (input.id || '') + ' ' + (input.getAttribute('data-key') || '');
        // Skip auto-generated primary LotNumber on Create Inspection Lot
        if (/Lot\.LotNumber|Lot_LotNumber/i.test(token)) return null;

        for (var i = 0; i < lookupRules.length; i++) {
            if (lookupRules[i].re.test(token)) return lookupRules[i];
        }
        return null;
    }

    function fetchLookup(kind) {
        if (!lookupCache[kind]) {
            lookupCache[kind] = fetch('/ui-lookups/' + encodeURIComponent(kind), { credentials: 'same-origin' })
                .then(function (r) { return r.ok ? r.json() : []; })
                .catch(function () { return []; });
        }
        return lookupCache[kind];
    }

    function ensureDatalist(kind, items) {
        var listId = 'yuktira-lookup-' + kind;
        var dl = document.getElementById(listId);
        if (!dl) {
            dl = document.createElement('datalist');
            dl.id = listId;
            document.body.appendChild(dl);
        }
        if (!dl.dataset.populated) {
            dl.innerHTML = '';
            items.forEach(function (it) {
                var opt = document.createElement('option');
                opt.value = it.value || '';
                if (it.label && it.label !== it.value) opt.label = it.label;
                dl.appendChild(opt);
            });
            dl.dataset.populated = '1';
        }
        return listId;
    }

    function enhanceInput(input) {
        if (input.dataset.hintBound) return;
        var rule = detectRule(input);
        if (!rule) return;
        input.dataset.hintBound = '1';

        fetchLookup(rule.kind).then(function (items) {
            if (!items || !items.length) return;
            var listId = ensureDatalist(rule.kind, items);
            input.setAttribute('list', listId);

            var preview = items.slice(0, 3).map(function (x) { return x.value; }).join(', ');
            var more = items.length > 3 ? ' (+' + (items.length - 3) + ' more)' : '';
            if (!input.placeholder) {
                input.placeholder = 'Select or type (e.g. ' + preview + ')';
            }

            var fieldWrap = input.closest('.ent-field, .zqm-field, .mb-3, .form-group');
            if (fieldWrap && !fieldWrap.querySelector('.ent-selection-hint')) {
                var hint = document.createElement('small');
                hint.className = 'ent-selection-hint text-muted';
                hint.style.cssText = 'display:block;font-size:11px;margin-top:3px;opacity:.85;';
                hint.textContent = 'Available: ' + preview + more;
                fieldWrap.appendChild(hint);
            }

            if (rule.namePair) {
                input.addEventListener('change', function () {
                    var val = (input.value || '').trim().toLowerCase();
                    var match = items.find(function (x) { return (x.value || '').toLowerCase() === val; });
                    if (!match || !match.name) return;
                    var scope = input.closest('form, tr, .zqm-filter') || document;
                    scope.querySelectorAll('input').forEach(function (sib) {
                        var sibTok = (sib.name || '') + ' ' + (sib.id || '');
                        if (sib !== input && rule.namePair.test(sibTok) && !sib.value) {
                            sib.value = match.name;
                        }
                    });
                });
            }
        });
    }

    function enhanceAll(root) {
        (root || document).querySelectorAll('input').forEach(enhanceInput);
    }

    document.addEventListener('DOMContentLoaded', function () {
        enhanceAll(document);
        var obs = new MutationObserver(function (mutations) {
            mutations.forEach(function (m) {
                m.addedNodes.forEach(function (node) {
                    if (node.nodeType === 1) {
                        if (node.tagName === 'INPUT') enhanceInput(node);
                        else enhanceAll(node);
                    }
                });
            });
        });
        obs.observe(document.body, { childList: true, subtree: true });
    });
})();
