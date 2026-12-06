const API_BASE = 'http://localhost:5106';

// Fields configuration for each table, including the title, primary key field and the other fields to display in the editor
const SCHEMAS = {
    users: {
        title: 'User',
        idField: 'userId',
        fields: [
            { name: 'name', label: 'Full Name', type: 'text', required: true },
            { name: 'email', label: 'Email', type: 'email', required: true },
            { name: 'phoneNumber', label: 'Phone Number', type: 'text' },
            { name: 'birthDate', label: 'Birth Date', type: 'date' },
            { name: 'username', label: 'Username', type: 'text', required: true },
            { name: 'password', label: 'Password (min 8 chars, A-z, 0-9, symbol)', type: 'password' },
            {
                name: 'roleId', label: 'Role', type: 'select', required: true,
                options: [
                    { value: 1, text: 'Admin' },
                    { value: 2, text: 'Manager' },
                    { value: 3, text: 'Tester' },
                    { value: 4, text: 'Developer' }
                ]
            },
            { name: 'isActive', label: 'Active', type: 'checkbox', default: true }
        ]
    },
    organizations: {
        title: 'Organization',
        idField: 'organizationId',
        fields: [
            { name: 'organizationName', label: 'Organization', type: 'text', required: true },
            { name: 'email', label: 'Email', type: 'email' },
            { name: 'representerName', label: 'Representative', type: 'text' },
            { name: 'adminId', label: 'Managed By', type: 'select', source: 'admins', allowEmpty: true }
        ]
    },
    projects: {
        title: 'Project',
        idField: 'projectId',
        fields: [
            { name: 'projectName', label: 'Project Title', type: 'text', required: true },
            { name: 'organizationId', label: 'Organization', type: 'select', source: 'organizations', required: true },
            { name: 'managerId', label: 'Managed By', type: 'select', source: 'managers', allowEmpty: true },
            { name: 'status', label: 'Status', type: 'text', default: 'Active' }
        ]
    },
    tests: {
        title: 'Test',
        idField: 'testingId',
        fields: [
            { name: 'testingName', label: 'Test Title', type: 'text', required: true },
            { name: 'projectId', label: 'Project', type: 'select', source: 'projects', required: true },
            { name: 'testerId', label: 'Tested By', type: 'select', source: 'testers', allowEmpty: true },
            { name: 'description', label: 'Description', type: 'textarea' },
            { name: 'status', label: 'Status', type: 'text', default: 'Open' }
        ]
    },
    solutions: {
        title: 'Solution',
        idField: 'solutionId',
        fields: [
            { name: 'solutionName', label: 'Solution Title', type: 'text', required: true },
            { name: 'testingId', label: 'Test', type: 'select', source: 'tests', allowEmpty: true },
            { name: 'developerId', label: 'Submitted By', type: 'select', source: 'developers', allowEmpty: true },
            { name: 'solution1', label: 'Solution Description', type: 'textarea' },
            { name: 'status', label: 'Status', type: 'text', default: 'Pending' }
        ]
    }
};

const params = new URLSearchParams(window.location.search);
const table = params.get('table');
const mode = params.get('mode');
const id = params.get('id');

async function loadLookups() {
    const lookups = { admins: [], managers: [], testers: [], developers: [], organizations: [], projects: [], tests: [] };
    
    const [usersRes, orgsRes, projRes, testsRes] = await Promise.all([
        fetch(`${API_BASE}/api/tables/users`, { credentials: 'include' }).catch(() => null),
        fetch(`${API_BASE}/api/tables/organizations`, { credentials: 'include' }).catch(() => null),
        fetch(`${API_BASE}/api/tables/projects`, { credentials: 'include' }).catch(() => null),
        fetch(`${API_BASE}/api/tables/tests`, { credentials: 'include' }).catch(() => null)
    ]);

    if (usersRes && usersRes.ok) {
        const users = await usersRes.json();
        lookups.admins = users.filter(u => u.roleId === 1).map(u => ({ value: u.userId, text: `${u.name}` }));
        lookups.managers = users.filter(u => u.roleId === 2).map(u => ({ value: u.userId, text: `${u.name}` }));
        lookups.testers = users.filter(u => u.roleId === 3).map(u => ({ value: u.userId, text: `${u.name}` }));
        lookups.developers = users.filter(u => u.roleId === 4).map(u => ({ value: u.userId, text: `${u.name}` }));
    }
    if (orgsRes && orgsRes.ok) {
        const orgs = await orgsRes.json();
        lookups.organizations = orgs.map(o => ({ value: o.organizationId, text: o.organizationName }));
    }
    if (projRes && projRes.ok) {
        const projs = await projRes.json();
        lookups.projects = projs.map(p => ({ value: p.projectId, text: p.projectName }));
    }
    if (testsRes && testsRes.ok) {
        const tests = await testsRes.json();
        lookups.tests = tests.map(t => ({ value: t.testingId, text: t.testingName }));
    }

    return lookups;
}

document.addEventListener('DOMContentLoaded', async () => {
    const schema = SCHEMAS[table];
    if (!schema) {
        window.location.href = 'dashboard.html';
        return;
    }

    document.getElementById('pageTitle').textContent =
        (mode === 'edit' ? `Edit ${schema.title}` : `Create ${schema.title}`);

    const [lookups, existingData] = await Promise.all([
        loadLookups(),
        (mode === 'edit' && id)
            ? fetch(`${API_BASE}/api/tables/${table}`, { credentials: 'include' })
                .then(r => r.ok ? r.json() : [])
                .then(rows => rows.find(r => String(r[schema.idField]) === String(id)) || {})
            : Promise.resolve({})
    ]);

   const container = document.getElementById('fieldsContainer');
    container.innerHTML = '';

    schema.fields.forEach(f => {
        const div = document.createElement('div');
        div.className = 'form-group';
        const val = mode === 'edit' ? (existingData[f.name] ?? '') : (f.default ?? '');
        const isReq = f.required && !(mode === 'edit' && f.name === 'password');
        const labelClass = isReq ? 'class="required"' : '';

        if (f.type === 'checkbox') {
            div.innerHTML = `<label style="display: flex; align-items: center; gap: 8px; cursor: pointer;">
                <input type="checkbox" name="${f.name}" ${val ? 'checked' : ''}> ${f.label}
            </label>`;
        } else if (f.type === 'textarea') {
            div.innerHTML = `<label ${labelClass}>${f.label}:</label>
                <textarea name="${f.name}" rows="4" ${isReq ? 'required' : ''}>${val}</textarea>`;
        } else if (f.type === 'select') {
            const opts = f.options || lookups[f.source] || [];
            let optionsHtml = f.allowEmpty ? `<option value="">— Not selected —</option>` : '';
            optionsHtml += opts.map(opt =>
                `<option value="${opt.value}" ${String(opt.value) === String(val) ? 'selected' : ''}>${opt.text}</option>`
            ).join('');
            div.innerHTML = `<label ${labelClass}>${f.label}:</label>
                <select name="${f.name}" ${isReq ? 'required' : ''}>${optionsHtml}</select>`;
        } else {
            div.innerHTML = `<label ${labelClass}>${f.label}:</label>
                <input type="${f.type}" name="${f.name}" value="${val}" ${isReq ? 'required' : ''}>`;
        }

        container.appendChild(div);
    });


    document.getElementById('btnCancel').addEventListener('click', () => {
        window.location.href = `dashboard.html?tab=${table}`;
    });

    document.getElementById('editorForm').addEventListener('submit', async (e) => {
        e.preventDefault();
        const formData = new FormData(e.target);
        const payload = {};

        schema.fields.forEach(f => {
            const raw = formData.get(f.name);
            if (f.type === 'checkbox') payload[f.name] = formData.has(f.name);
            else if (f.type === 'number' || f.type === 'select') payload[f.name] = raw === '' ? null : Number(raw);
            else payload[f.name] = raw === '' ? null : raw;
        });

        const url = mode === 'edit' ? `${API_BASE}/api/tables/${table}/${id}` : `${API_BASE}/api/tables/${table}`;
        const method = mode === 'edit' ? 'PUT' : 'POST';

        const res = await fetch(url, {
            method,
            headers: { 'Content-Type': 'application/json' },
            credentials: 'include',
            body: JSON.stringify(payload)
        });

        if (res.ok) {
            window.location.href = `dashboard.html?tab=${table}`;
        } else {
            const err = await res.json().catch(() => ({}));
            alert(err.message || 'Error saving record!');
        }
    });
});
