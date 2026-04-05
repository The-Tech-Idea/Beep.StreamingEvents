/**
 * NavigationManager — Beep Streaming Platform Documentation
 * Adapted from Beep DME navigation.js
 */

class NavigationManager {
    constructor() {
        this.currentPage = window.location.pathname.split('/').pop() || 'index.html';
        this.navigationMapping = this.createNavigationMapping();
        this.init();
    }

    createNavigationMapping() {
        return {
            'index.html':                   { activeId: 'nav-home',                openSection: null },
            'getting-started.html':         { activeId: 'nav-getting-started-page',openSection: 'nav-getting-started' },
            'runtime-bootstrap.html':       { activeId: 'nav-runtime-bootstrap',   openSection: 'nav-getting-started' },
            'bootstrap-wizard.html':        { activeId: 'nav-bootstrap-wizard',    openSection: 'nav-getting-started' },
            'node-management.html':         { activeId: 'nav-node-management',     openSection: 'nav-node-cluster' },
            'cluster-management.html':      { activeId: 'nav-cluster-management',  openSection: 'nav-node-cluster' },
            'topic-management.html':        { activeId: 'nav-topic-management',    openSection: 'nav-messaging' },
            'produce-consume.html':         { activeId: 'nav-produce-consume',     openSection: 'nav-messaging' },
            'consumer-groups.html':         { activeId: 'nav-consumer-groups',     openSection: 'nav-messaging' },
            'stream-functions.html':        { activeId: 'nav-stream-functions',    openSection: 'nav-processing' },
            'connectors.html':              { activeId: 'nav-connectors',          openSection: 'nav-processing' },
            'beepql.html':                  { activeId: 'nav-beepql',              openSection: 'nav-processing' },
            'dead-letter-queue.html':       { activeId: 'nav-dlq',                 openSection: 'nav-reliability' },
            'saga-outbox.html':             { activeId: 'nav-saga-outbox',         openSection: 'nav-reliability' },
            'schema-registry.html':         { activeId: 'nav-schema-registry',     openSection: 'nav-reliability' },
            'encryption-security.html':     { activeId: 'nav-encryption',          openSection: 'nav-security' },
            'rate-limiting.html':           { activeId: 'nav-rate-limiting',        openSection: 'nav-security' },
            'tenant-management.html':       { activeId: 'nav-tenant-management',   openSection: 'nav-tenancy' },
            'kv-object-store.html':         { activeId: 'nav-kv-object-store',     openSection: 'nav-tenancy' },
            'health-metrics.html':          { activeId: 'nav-health-metrics',      openSection: 'nav-observability' },
            'observability-advanced.html':   { activeId: 'nav-observability-adv',   openSection: 'nav-observability' },
            'geo-replication.html':         { activeId: 'nav-geo-replication',     openSection: 'nav-replication' },
            'storage-management.html':      { activeId: 'nav-storage-management',  openSection: 'nav-storage' },
            'storage-providers.html':       { activeId: 'nav-storage-providers',   openSection: 'nav-storage' },
            'interactive-repl.html':        { activeId: 'nav-repl',                openSection: 'nav-devtools' },
            'configuration-reference.html': { activeId: 'nav-config-ref',          openSection: 'nav-devtools' },
            'testing-dx.html':              { activeId: 'nav-testing-dx',          openSection: 'nav-devtools' },
            'ai-mcp.html':                  { activeId: 'nav-ai-mcp',             openSection: 'nav-devtools' },
            'packaging-distribution.html':  { activeId: 'nav-packaging',           openSection: 'nav-deployment' },
            'docker-kubernetes.html':       { activeId: 'nav-docker-k8s',          openSection: 'nav-deployment' },
            'api-reference.html':           { activeId: 'nav-api-reference',       openSection: 'nav-reference' },
            'best-practices.html':          { activeId: 'nav-best-practices',      openSection: 'nav-reference' },
            'examples.html':               { activeId: 'nav-examples',            openSection: 'nav-reference' },
            'architecture.html':            { activeId: 'nav-architecture',            openSection: 'nav-architecture-section' },
            'architecture-boundaries.html': { activeId: 'nav-architecture-boundaries', openSection: 'nav-architecture-section' },
            'interceptors.html':            { activeId: 'nav-interceptors',            openSection: 'nav-processing' },
            'pipeline.html':                { activeId: 'nav-pipeline',                openSection: 'nav-processing' },
            'reactive.html':                { activeId: 'nav-reactive',                openSection: 'nav-processing' },
            'replay.html':                  { activeId: 'nav-replay',                  openSection: 'nav-processing' },
            'in-memory-file-map.html':      { activeId: 'nav-in-memory-file-map',      openSection: 'nav-reference' },
            'scheduling.html':              { activeId: 'nav-scheduling',              openSection: 'nav-reliability' },
            'adapters.html':                { activeId: 'nav-adapters',                openSection: 'nav-processing' },
            'quota-enforcement.html':       { activeId: 'nav-quota-enforcement',       openSection: 'nav-security' },
            'admin-setup.html':              { activeId: 'nav-admin-setup',             openSection: 'nav-security' },
        };
    }

    getNavigationHTML() {
        return `
            <div class="logo">
                <div class="logo-icon"><i class="bi bi-broadcast"></i></div>
                <div class="logo-text">
                    <h2>Beep Streaming</h2>
                    <span class="version">v1.0</span>
                </div>
            </div>

            <div class="search-container">
                <input type="text" class="search-input" placeholder="Search docs..."
                       oninput="searchDocs(this.value)">
            </div>

            <nav>
                <ul class="nav-menu">
                    <li><a href="index.html" id="nav-home"><i class="bi bi-house-fill"></i> Home</a></li>

                    <li class="has-submenu" id="nav-getting-started">
                        <a href="#"><i class="bi bi-rocket-takeoff"></i> Getting Started</a>
                        <ul class="submenu">
                            <li><a href="getting-started.html"    id="nav-getting-started-page">Installation &amp; First Run</a></li>
                            <li><a href="runtime-bootstrap.html"  id="nav-runtime-bootstrap">Runtime Bootstrap</a></li>
                            <li><a href="bootstrap-wizard.html"   id="nav-bootstrap-wizard">Bootstrap Wizard</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-architecture-section">
                        <a href="#"><i class="bi bi-diagram-2"></i> Architecture</a>
                        <ul class="submenu">
                            <li><a href="architecture.html"            id="nav-architecture">Platform Architecture</a></li>
                            <li><a href="architecture-boundaries.html" id="nav-architecture-boundaries">Architecture Boundaries</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-node-cluster">
                        <a href="#"><i class="bi bi-diagram-3"></i> Node &amp; Cluster</a>
                        <ul class="submenu">
                            <li><a href="node-management.html"    id="nav-node-management">Node Management</a></li>
                            <li><a href="cluster-management.html" id="nav-cluster-management">Cluster Management</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-messaging">
                        <a href="#"><i class="bi bi-chat-square-dots"></i> Messaging</a>
                        <ul class="submenu">
                            <li><a href="topic-management.html"   id="nav-topic-management">Topic Management</a></li>
                            <li><a href="produce-consume.html"    id="nav-produce-consume">Produce &amp; Consume</a></li>
                            <li><a href="consumer-groups.html"    id="nav-consumer-groups">Consumer Groups</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-processing">
                        <a href="#"><i class="bi bi-gear-wide-connected"></i> Stream Processing</a>
                        <ul class="submenu">
                            <li><a href="stream-functions.html"   id="nav-stream-functions">Stream Functions</a></li>
                            <li><a href="connectors.html"         id="nav-connectors">Connectors</a></li>
                            <li><a href="beepql.html"             id="nav-beepql">BeepQL Query Engine</a></li>
                            <li><a href="interceptors.html"        id="nav-interceptors">Interceptors</a></li>
                            <li><a href="pipeline.html"            id="nav-pipeline">Pipeline Guide</a></li>
                            <li><a href="reactive.html"            id="nav-reactive">Reactive Streaming</a></li>
                            <li><a href="replay.html"              id="nav-replay">Replay Guide</a></li>
                            <li><a href="adapters.html"            id="nav-adapters">Adapters Guide</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-reliability">
                        <a href="#"><i class="bi bi-shield-check"></i> Reliability</a>
                        <ul class="submenu">
                            <li><a href="dead-letter-queue.html"  id="nav-dlq">Dead Letter Queue</a></li>
                            <li><a href="saga-outbox.html"        id="nav-saga-outbox">Saga &amp; Outbox</a></li>
                            <li><a href="schema-registry.html"    id="nav-schema-registry">Schema Registry</a></li>
                            <li><a href="scheduling.html"          id="nav-scheduling">Scheduling Guide</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-security">
                        <a href="#"><i class="bi bi-lock-fill"></i> Security &amp; Access</a>
                        <ul class="submenu">
                            <li><a href="encryption-security.html" id="nav-encryption">Encryption &amp; Auth</a></li>
                            <li><a href="rate-limiting.html"          id="nav-rate-limiting">Rate Limiting &amp; Quotas</a></li>
                            <li><a href="quota-enforcement.html"       id="nav-quota-enforcement">Quota Enforcement</a></li>
                            <li><a href="admin-setup.html"            id="nav-admin-setup">Admin Setup &amp; Persistence</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-tenancy">
                        <a href="#"><i class="bi bi-people-fill"></i> Multi-Tenancy</a>
                        <ul class="submenu">
                            <li><a href="tenant-management.html"  id="nav-tenant-management">Tenant Management</a></li>
                            <li><a href="kv-object-store.html"    id="nav-kv-object-store">KV &amp; Object Store</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-observability">
                        <a href="#"><i class="bi bi-activity"></i> Observability</a>
                        <ul class="submenu">
                            <li><a href="health-metrics.html"          id="nav-health-metrics">Health &amp; Metrics</a></li>
                            <li><a href="observability-advanced.html"  id="nav-observability-adv">Alerts, Lineage &amp; History</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-replication">
                        <a href="#"><i class="bi bi-globe2"></i> Geo-Replication</a>
                        <ul class="submenu">
                            <li><a href="geo-replication.html"    id="nav-geo-replication">Replication Management</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-storage">
                        <a href="#"><i class="bi bi-database-fill"></i> Storage</a>
                        <ul class="submenu">
                            <li><a href="storage-management.html" id="nav-storage-management">Storage Management</a></li>
                            <li><a href="storage-providers.html"  id="nav-storage-providers">Provider Reference</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-devtools">
                        <a href="#"><i class="bi bi-terminal-fill"></i> Developer Tools</a>
                        <ul class="submenu">
                            <li><a href="interactive-repl.html"        id="nav-repl">Interactive REPL</a></li>
                            <li><a href="configuration-reference.html" id="nav-config-ref">Configuration Reference</a></li>
                            <li><a href="testing-dx.html"              id="nav-testing-dx">Testing &amp; DX</a></li>
                            <li><a href="ai-mcp.html"                  id="nav-ai-mcp">AI &amp; MCP Integration</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-deployment">
                        <a href="#"><i class="bi bi-box-seam"></i> Deployment</a>
                        <ul class="submenu">
                            <li><a href="packaging-distribution.html" id="nav-packaging">Packaging &amp; Distribution</a></li>
                            <li><a href="docker-kubernetes.html"      id="nav-docker-k8s">Docker &amp; Kubernetes</a></li>
                        </ul>
                    </li>

                    <li class="has-submenu" id="nav-reference">
                        <a href="#"><i class="bi bi-book-fill"></i> Reference</a>
                        <ul class="submenu">
                            <li><a href="api-reference.html"   id="nav-api-reference">API Reference</a></li>
                            <li><a href="best-practices.html"  id="nav-best-practices">Best Practices</a></li>
                            <li><a href="examples.html"            id="nav-examples">Code Examples</a></li>
                            <li><a href="in-memory-file-map.html"  id="nav-in-memory-file-map">In-Memory File Map</a></li>
                        </ul>
                    </li>
                </ul>
            </nav>
        `;
    }

    init() {
        document.addEventListener('DOMContentLoaded', () => {
            this.loadNavigation();
            this.applyStoredTheme();
        });
    }

    loadNavigation() {
        const sidebar = document.getElementById('sidebar');
        if (!sidebar) { console.error('Sidebar element not found'); return; }
        sidebar.innerHTML = this.getNavigationHTML();
        this.setupNavigation();
    }

    setupNavigation() {
        this.setActiveStates();
        this.setupSubmenuToggles();
    }

    setActiveStates() {
        const mapping = this.navigationMapping[this.currentPage];
        if (!mapping) return;

        if (mapping.activeId) {
            const el = document.getElementById(mapping.activeId);
            if (el) el.classList.add('active');
        }

        if (mapping.openSection) {
            const section = document.getElementById(mapping.openSection);
            if (section) section.classList.add('open');
        }
    }

    setupSubmenuToggles() {
        document.querySelectorAll('.has-submenu > a').forEach(item => {
            item.addEventListener('click', function (e) {
                e.preventDefault();
                this.parentElement.classList.toggle('open');
            });
        });
    }

    applyStoredTheme() {
        const stored = localStorage.getItem('beep-stream-theme');
        if (stored === 'dark') {
            document.documentElement.setAttribute('data-theme', 'dark');
            const icon = document.getElementById('theme-icon');
            if (icon) { icon.classList.remove('bi-sun-fill'); icon.classList.add('bi-moon-fill'); }
        }
    }
}

/* ── Global helpers ── */

function toggleTheme() {
    const html = document.documentElement;
    const isDark = html.getAttribute('data-theme') === 'dark';
    const icon = document.getElementById('theme-icon');

    if (isDark) {
        html.removeAttribute('data-theme');
        localStorage.setItem('beep-stream-theme', 'light');
        if (icon) { icon.classList.remove('bi-moon-fill'); icon.classList.add('bi-sun-fill'); }
    } else {
        html.setAttribute('data-theme', 'dark');
        localStorage.setItem('beep-stream-theme', 'dark');
        if (icon) { icon.classList.remove('bi-sun-fill'); icon.classList.add('bi-moon-fill'); }
    }
}

function toggleSidebar() {
    const sidebar = document.getElementById('sidebar');
    if (sidebar) sidebar.classList.toggle('open');
}

function searchDocs(query) {
    const q = query.toLowerCase().trim();
    document.querySelectorAll('.nav-menu a').forEach(link => {
        const text = link.textContent.toLowerCase();
        const li = link.closest('li');
        if (li) li.style.display = (!q || text.includes(q)) ? '' : 'none';
    });
    if (!q) {
        document.querySelectorAll('.nav-menu li').forEach(li => li.style.display = '');
    }
}

/* Initialise */
const navManager = new NavigationManager();
