const API_BASE = 'http://localhost:5106';

// Fields that are primary keys for each table, used for edit/delete operations
const PRIMARY_KEYS = {
    users: 'userId',
    organizations: 'organizationId',
    projects: 'projectId',
    tests: 'testingId',
    solutions: 'solutionId'
};

// Mapping of role IDs to their names for display purposes
const ROLE_NAMES = {
    1: 'Admin',
    2: 'Manager',
    3: 'Tester',
    4: 'Developer'
};

// Mapping of column names to user-friendly labels for display in the table
const COLUMN_LABELS = {
    // Common fields
    status: 'Status',
    createdAt: 'Created At',
    updatedAt: 'Updated At',
    email: 'Email',

    // Users
    userId: 'ID',
    name: 'Full Name',
    phoneNumber: 'Phone Number',
    birthDate: 'Birth Date',
    username: 'Username',
    roleId: 'System Role',
    isActive: 'Active',

    // Organizations
    organizationId: 'ID',
    organizationName: 'Organization',
    representerName: 'Representative',
    adminName: 'Managed By',

    // Projects
    projectId: 'ID',
    projectName: 'Project Title',
    managerName: 'Managed By',

    // Tests
    testingId: 'ID',
    testingName: 'Test Title',
    testerName: 'Tested By',
    description: 'Description',

    // Solutions
    solutionId: 'ID',
    solutionName: 'Solution Title',
    developerName: 'Submitted By',
    solution1: 'Solution Description'
};

let currentTable = null;
let selectedRow = null;

document.addEventListener('DOMContentLoaded', async () => {
    // Check if the user is logged in and get their role
    const meRes = await fetch(`${API_BASE}/api/me`, { credentials: 'include' });
    if (!meRes.ok) {
        window.location.href = '/frontend/pages/login.html';
        return;
    }
    const user = await meRes.json();
    const userRole = String(user.roleId);

    // Show only tabs available for this role
    const tabs = document.querySelectorAll('.tab-btn');
    let firstTab = null;

    tabs.forEach(tab => {
        const allowedRoles = tab.dataset.roles.split(',');
        if (allowedRoles.includes(userRole)) {
            tab.style.display = 'inline-block';
            if (!firstTab) firstTab = tab;
            tab.addEventListener('click', () => selectTab(tab));
        } else {
            tab.style.display = 'none';
        }
    });

    // Select the tab based on the URL parameter or default to the first available tab
    const savedTab = new URLSearchParams(window.location.search).get('tab');
    const targetTab = Array.from(tabs).find(t => t.dataset.table === savedTab && t.style.display !== 'none') || firstTab;
    
    if (targetTab) {
        selectTab(targetTab);
    }

    // Auto-refresh every 30 seconds
    setInterval(() => {
        if (currentTable) loadTable(currentTable);
    }, 30000);

    // Button event listeners
    document.getElementById('btnRefresh').addEventListener('click', () => loadTable(currentTable));

    document.getElementById('btnCreate').addEventListener('click', () => {
        // Go to the editor page in create mode for the current table
        window.location.href = `editor.html?table=${currentTable}&mode=create`;
    });

    document.getElementById('btnEdit').addEventListener('click', () => {
        if (!selectedRow) return;
        const id = selectedRow[PRIMARY_KEYS[currentTable]];
        // Go to the editor page in edit mode for the selected record
        window.location.href = `editor.html?table=${currentTable}&mode=edit&id=${id}`;
    });

    document.getElementById('btnDelete').addEventListener('click', deleteRecord);
});

async function selectTab(tabElement) {
    document.querySelectorAll('.tab-btn').forEach(b => b.classList.remove('active'));
    tabElement.classList.add('active');

    currentTable = tabElement.dataset.table;
    selectedRow = null;
    updateButtons();
    await loadTable(currentTable);
}

async function loadTable(tableName) {
    const res = await fetch(`${API_BASE}/api/tables/${tableName}`, { credentials: 'include' });
    if (!res.ok) return;

    const rows = await res.json();
    const thead = document.getElementById('tableHead');
    const tbody = document.getElementById('tableBody');

    thead.innerHTML = '';
    tbody.innerHTML = '';
    selectedRow = null;
    updateButtons();

    if (rows.length === 0) {
        tbody.innerHTML = '<tr><td>No records found</td></tr>';
        return;
    }

    // Table header
    const cols = Object.keys(rows[0]).filter(c => !['adminId', 'organizationId', 'managerId', 'projectId', 'testerId', 'testingId', 'developerId'].includes(c) || c === PRIMARY_KEYS[tableName]);
    thead.innerHTML = '<tr>' + cols.map(c => `<th>${COLUMN_LABELS[c] || c}</th>`).join('') + '</tr>';

    // Table rows
   rows.forEach(row => {
        const tr = document.createElement('tr');
        tr.innerHTML = cols.map(c => {
            let val = row[c];
            if (c === 'roleId') {
                val = ROLE_NAMES[val] || val;
            } else if (val === null || val === undefined) {
                val = '—';
            } else if (typeof val === 'boolean') {
                val = val ? '✅ Yes' : '❌ No';
            } else if ((c === 'createdAt' || c === 'updatedAt') && typeof val === 'string') {
                val = new Date(val).toLocaleString('en-GB'); // Format: DD/MM/YYYY, HH:MM:SS
            }

            return `<td>${val}</td>`;
        }).join('');

        tr.addEventListener('click', () => {
            document.querySelectorAll('#tableBody tr').forEach(r => r.classList.remove('selected'));
            tr.classList.add('selected');
            selectedRow = row;
            updateButtons();
        });

        tbody.appendChild(tr);
    });

    document.getElementById('lastUpdate').textContent = `Updated: ${new Date().toLocaleTimeString()}`;
}

function updateButtons() {
    document.getElementById('btnEdit').disabled = !selectedRow;
    document.getElementById('btnDelete').disabled = !selectedRow;
}

async function deleteRecord() {
    if (!selectedRow || !confirm('Are you sure you want to delete the selected record?')) return;

    const id = selectedRow[PRIMARY_KEYS[currentTable]];
    const res = await fetch(`${API_BASE}/api/tables/${currentTable}/${id}`, {
        method: 'DELETE',
        credentials: 'include'
    });

    if (res.ok) {
        await loadTable(currentTable); // Automatically refresh the table after deletion
    } else {
        alert('Error occurred while deleting the record!');
    }
}
