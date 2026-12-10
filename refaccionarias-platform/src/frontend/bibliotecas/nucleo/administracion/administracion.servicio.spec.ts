import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJE_SERVIDOR, MENSAJE_SIN_PERMISO, MENSAJE_SIN_RED } from '../sesion/mensajes';
import { MENSAJE_NO_EXISTE, MENSAJE_VERSION_OBSOLETA, errorUi } from './administracion.errores';
import { AdministracionServicio } from './administracion.servicio';

const BASE = '/api/v1/core';

function preparar() {
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { urlApi: '/api/v1', tokenTerminal: null } },
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  return {
    api: TestBed.inject(AdministracionServicio),
    ctl: TestBed.inject(HttpTestingController),
  };
}

const ID = '11111111-1111-1111-1111-111111111111';
const OTRO = '22222222-2222-2222-2222-222222222222';

/** Falla con un cuerpo de error del servidor (catalogo-api §1). */
function falla(status: number, cuerpo: object | null = null): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: cuerpo });
}

describe('AdministracionServicio: contrato exacto con el servidor (IT-016, criterio 2; catalogo-api §2)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  describe('usuarios', () => {
    it('lista con ?pagina y ?tamano y, solo si se pide, ?estado; no manda nada más', async () => {
      const { api, ctl } = preparar();
      const p = api.listarUsuarios({ pagina: 3, tamano: 50, estado: 'bloqueado' });
      const q = ctl.expectOne(`${BASE}/usuarios?pagina=3&tamano=50&estado=bloqueado`);
      expect(q.request.method).toBe('GET');
      q.flush({ datos: [], pagina: 3, tamano: 50, total: 0 });
      const r = await p;
      expect(r.ok && r.valor.pagina).toBe(3);

      const sin = api.listarUsuarios({ pagina: 1, tamano: 50, estado: null });
      ctl
        .expectOne(`${BASE}/usuarios?pagina=1&tamano=50`)
        .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
      await sin;
    });

    it('CP-CORE-65: historial de accesos, GET con ?pagina y ?tamano y nada más (SPEC-CORE-001 §5.1)', async () => {
      const { api, ctl } = preparar();
      const p = api.listarAccesos(ID, { pagina: 2, tamano: 20 });
      const q = ctl.expectOne(`${BASE}/usuarios/${ID}/accesos?pagina=2&tamano=20`);
      expect(q.request.method).toBe('GET');
      q.flush({ datos: [], pagina: 2, tamano: 20, total: 20 });
      const r = await p;
      expect(r.ok && r.valor.total).toBe(20);
    });

    it('alta: POST con nombreAcceso, nombre y la contraseña solo si se captura; nunca empresa ni sucursal', async () => {
      const { api, ctl } = preparar();
      const p = api.crearUsuario({ nombreAcceso: 'ana', nombre: 'Ana', contrasena: 'abc12345' });
      const q = ctl.expectOne(`${BASE}/usuarios`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({
        nombreAcceso: 'ana',
        nombre: 'Ana',
        contrasena: 'abc12345',
      });
      q.flush({ id: ID }, { status: 201, statusText: 'Created' });
      await p;

      const sinContrasena = api.crearUsuario({ nombreAcceso: 'luis', nombre: 'Luis' });
      const q2 = ctl.expectOne(`${BASE}/usuarios`);
      expect(q2.request.body).toEqual({ nombreAcceso: 'luis', nombre: 'Luis' });
      expect('contrasena' in q2.request.body).toBe(false);
      q2.flush({ id: OTRO }, { status: 201, statusText: 'Created' });
      await sinContrasena;
    });

    it('edición: PUT /usuarios/{id} con nombre y version (obligatoria)', async () => {
      const { api, ctl } = preparar();
      const p = api.editarUsuario(ID, 'Ana María', 4);
      const q = ctl.expectOne(`${BASE}/usuarios/${ID}`);
      expect(q.request.method).toBe('PUT');
      expect(q.request.body).toEqual({ nombre: 'Ana María', version: 4 });
      q.flush({ id: ID });
      await p;
    });

    it.each(['bloquear', 'desbloquear', 'desactivar', 'reactivar'] as const)(
      'estado: POST /usuarios/{id}/%s sin cuerpo',
      async (accion) => {
        const { api, ctl } = preparar();
        const p = api.cambiarEstadoDeUsuario(ID, accion);
        const q = ctl.expectOne(`${BASE}/usuarios/${ID}/${accion}`);
        expect(q.request.method).toBe('POST');
        expect(q.request.body).toBeNull();
        q.flush({ id: ID });
        await p;
      },
    );

    it('restablecer (IT-015): POST /usuarios/{id}/restablecer-contrasena y devuelve temporal y vencimiento', async () => {
      const { api, ctl } = preparar();
      const p = api.restablecerContrasena(ID);
      const q = ctl.expectOne(`${BASE}/usuarios/${ID}/restablecer-contrasena`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toBeNull();
      q.flush({ contrasenaTemporal: 'Ab3dE5gH', venceEn: '2026-12-03T10:00:00Z' });
      const r = await p;
      expect(r.ok && r.valor).toEqual({
        contrasenaTemporal: 'Ab3dE5gH',
        venceEn: '2026-12-03T10:00:00Z',
      });
    });

    it('asignaciones: GET, POST con rolId, tipoAlcance en camelCase y alcanceId, y DELETE por id', async () => {
      const { api, ctl } = preparar();
      const g = api.listarAsignaciones(ID);
      expect(ctl.expectOne(`${BASE}/usuarios/${ID}/asignaciones`).request.method).toBe('GET');
      ctl.match(`${BASE}/usuarios/${ID}/asignaciones`);
      void g;

      const p = api.asignar(ID, { rolId: OTRO, tipoAlcance: 'sucursal', alcanceId: ID });
      const q = ctl.expectOne(`${BASE}/usuarios/${ID}/asignaciones`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ rolId: OTRO, tipoAlcance: 'sucursal', alcanceId: ID });
      q.flush({ id: 'a1' }, { status: 201, statusText: 'Created' });
      await p;

      const d = api.quitarAsignacion(ID, 'a1');
      const q2 = ctl.expectOne(`${BASE}/usuarios/${ID}/asignaciones/a1`);
      expect(q2.request.method).toBe('DELETE');
      q2.flush(null, { status: 204, statusText: 'No Content' });
      expect((await d).ok).toBe(true);
    });
  });

  describe('roles y permisos', () => {
    it('lista paginada, detalle, catálogo de permisos y copia', async () => {
      const { api, ctl } = preparar();
      const l = api.listarRoles({ pagina: 2, tamano: 200 });
      ctl
        .expectOne(`${BASE}/roles?pagina=2&tamano=200`)
        .flush({ datos: [], pagina: 2, tamano: 200, total: 0 });
      await l;
      const o = api.obtenerRol(ID);
      expect(ctl.expectOne(`${BASE}/roles/${ID}`).request.method).toBe('GET');
      ctl.match(`${BASE}/roles/${ID}`);
      void o;
      const c = api.listarPermisos();
      ctl.expectOne(`${BASE}/permisos`).flush([]);
      expect((await c).ok).toBe(true);
      const k = api.copiarRol(ID, 'Mi copia');
      const q = ctl.expectOne(`${BASE}/roles/${ID}/copiar`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ nombre: 'Mi copia' });
      q.flush({ id: OTRO }, { status: 201, statusText: 'Created' });
      await k;
    });

    it('alta: POST con nombre y permisos {permiso, limite}; edición: PUT con la misma forma y version', async () => {
      const { api, ctl } = preparar();
      const datos = {
        nombre: 'Cajero',
        permisos: [
          { permiso: 'ven.venta.crear', limite: null },
          { permiso: 'ven.descuento.autorizar', limite: 5 },
        ],
      };
      const a = api.crearRol(datos);
      const q = ctl.expectOne(`${BASE}/roles`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual(datos);
      q.flush({ id: ID }, { status: 201, statusText: 'Created' });
      await a;

      const e = api.editarRol(ID, datos, 7);
      const q2 = ctl.expectOne(`${BASE}/roles/${ID}`);
      expect(q2.request.method).toBe('PUT');
      expect(q2.request.body).toEqual({ ...datos, version: 7 });
      q2.flush({ id: ID });
      await e;
    });
  });

  describe('sucursales, empresa y organización', () => {
    it('sucursales: lista, alta con código y nombre, PUT con nombre, zonaHoraria (nula para heredar) y version, y las tres transiciones', async () => {
      const { api, ctl } = preparar();
      const l = api.listarSucursales({ pagina: 1, tamano: 50 });
      ctl
        .expectOne(`${BASE}/sucursales?pagina=1&tamano=50`)
        .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
      await l;

      const a = api.crearSucursal('CEN', 'Centro');
      const q = ctl.expectOne(`${BASE}/sucursales`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ codigo: 'CEN', nombre: 'Centro' });
      q.flush({ id: ID }, { status: 201, statusText: 'Created' });
      await a;

      const az = api.crearSucursal('NOR', 'Norte', 'Zona/Prueba');
      const qz = ctl.expectOne(`${BASE}/sucursales`);
      expect(qz.request.body).toEqual({
        codigo: 'NOR',
        nombre: 'Norte',
        zonaHoraria: 'Zona/Prueba',
      });
      qz.flush({ id: ID }, { status: 201, statusText: 'Created' });
      await az;

      const ez = api.editarSucursal(ID, 'Centro 2', 3, 'Zona/Prueba');
      const qe = ctl.expectOne(`${BASE}/sucursales/${ID}`);
      expect(qe.request.body).toEqual({
        nombre: 'Centro 2',
        zonaHoraria: 'Zona/Prueba',
        version: 3,
      });
      qe.flush({ id: ID });
      await ez;

      const e = api.editarSucursal(ID, 'Centro 2', 3, null);
      const q2 = ctl.expectOne(`${BASE}/sucursales/${ID}`);
      expect(q2.request.method).toBe('PUT');
      expect(q2.request.body).toEqual({ nombre: 'Centro 2', zonaHoraria: null, version: 3 });
      q2.flush({ id: ID });
      await e;

      for (const accion of ['suspender', 'reactivar', 'baja'] as const) {
        const t = api.cambiarEstadoDeSucursal(ID, accion);
        const q3 = ctl.expectOne(`${BASE}/sucursales/${ID}/${accion}`);
        expect(q3.request.method).toBe('POST');
        q3.flush({ id: ID });
        await t;
      }
    });

    it('empresa propia: GET /empresas (una sola, de la sesión) y PUT con todos los datos y version', async () => {
      const { api, ctl } = preparar();
      const g = api.obtenerEmpresaPropia();
      ctl
        .expectOne(`${BASE}/empresas`)
        .flush({ datos: [{ id: ID, version: 2 }], pagina: 1, tamano: 50, total: 1 });
      const r = await g;
      expect(r.ok && r.valor).toEqual({ id: ID, version: 2 });

      const datos = {
        razonSocial: 'Empresa de Prueba SA',
        identificadorFiscal: 'XAXX010101000',
        moneda: 'MXN',
        zonaHoraria: 'America/Mexico_City',
        preciosConImpuesto: true,
      };
      const e = api.editarEmpresa(ID, datos, 2);
      const q = ctl.expectOne(`${BASE}/empresas/${ID}`);
      expect(q.request.method).toBe('PUT');
      expect(q.request.body).toEqual({ ...datos, version: 2 });
      q.flush({ id: ID });
      await e;
    });

    it('organización: solo GET (no hay edición)', async () => {
      const { api, ctl } = preparar();
      const p = api.obtenerOrganizacion();
      expect(ctl.expectOne(`${BASE}/organizacion`).request.method).toBe('GET');
      ctl.match(`${BASE}/organizacion`);
      void p;
    });
  });
});

describe('Errores de la API, uniformes y sin detalles internos (IT-016, criterio 5 y alcance 6)', () => {
  {
    it('404: «no existe o no tienes acceso»', () => {
      expect(errorUi(falla(404, { codigo: 'core.no_existe' }))).toMatchObject({
        clase: 'no-existe',
        mensaje: MENSAJE_NO_EXISTE,
        recargar: false,
      });
      expect(MENSAJE_NO_EXISTE).toBe('No existe o no tienes acceso.');
    });

    it('409 de versión obsoleta: ofrece recargar y explica que no se guardó nada', () => {
      const e = errorUi(falla(409, { codigo: 'core.version_obsoleta' }));
      expect(e.clase).toBe('version');
      expect(e.recargar).toBe(true);
      expect(e.mensaje).toBe(MENSAJE_VERSION_OBSOLETA);
    });

    it.each(['core.usuario.transicion_invalida', 'core.sucursal.transicion_invalida'])(
      '409 %s: transición no válida, sin ofrecer recargar',
      (codigo) => {
        const e = errorUi(falla(409, { codigo }));
        expect(e.clase).toBe('conflicto');
        expect(e.recargar).toBe(false);
        expect(e.mensaje).toMatch(/no es válida en el estado actual/);
      },
    );

    it('409 de rol semilla: dice que se copia', () => {
      expect(errorUi(falla(409, { codigo: 'core.rol.semilla_no_editable' })).mensaje).toMatch(
        /Cópialo/,
      );
    });

    it('422 por código: cada regla de CORE tiene su texto', () => {
      const codigos = [
        'core.asignacion.repetida',
        'core.asignacion.fuera_de_la_empresa',
        'core.empresa.identificador_fiscal_repetido',
        'core.empresa.ultimo_administrador',
        'core.organizacion.nombre_repetido',
        'core.rol.escalada_de_permisos',
        'core.rol.nombre_repetido',
        'core.rol.permiso_desconocido',
        'core.sucursal.codigo_repetido',
        'core.sucursal.es_la_de_la_sesion',
        'core.sucursal.suspension_impedida',
        'core.usuario.nombre_acceso_repetido',
      ];
      const textos = new Set(codigos.map((c) => errorUi(falla(422, { codigo: c })).mensaje));
      expect(textos.size).toBe(codigos.length);
      for (const c of codigos) expect(errorUi(falla(422, { codigo: c })).clase).toBe('regla');
    });

    it('422 desconocido: texto genérico, nunca el mensaje ni el código crudo del servidor', () => {
      const e = errorUi(
        falla(422, { codigo: 'BR-X-999', mensaje: 'SELECT * FROM core_usuario /* interno */' }),
      );
      expect(e.mensaje).not.toMatch(/SELECT|interno|BR-X-999/);
    });

    it('422 contrasena_no_cumple_politica: el motivo sale de detalle (largo, contiene-usuario, comun, repetida)', () => {
      const cuerpo = (...motivos: string[]) => ({
        codigo: 'core.usuario.contrasena_no_cumple_politica',
        mensaje: 'La contraseña no cumple la política (DEC-085): interno',
        detalle: motivos.map((m) => ({ campo: 'contrasena', mensaje: m })),
      });
      expect(errorUi(falla(422, cuerpo('largo'))).mensaje).toMatch(/largo permitido/);
      expect(errorUi(falla(422, cuerpo('contiene-usuario'))).mensaje).toMatch(/nombre de acceso/);
      expect(errorUi(falla(422, cuerpo('comun'))).mensaje).toMatch(/demasiado común/);
      expect(errorUi(falla(422, cuerpo('repetida'))).mensaje).toMatch(
        /igual a la actual o a la anterior/,
      );
      const dos = errorUi(falla(422, cuerpo('largo', 'comun'))).mensaje;
      expect(dos).toMatch(/largo permitido/);
      expect(dos).toMatch(/demasiado común/);
      expect(dos).not.toMatch(/DEC-085|interno/);
      // Un código de regla que no se conoce no se muestra.
      expect(errorUi(falla(422, cuerpo('algo-raro'))).mensaje).not.toMatch(/algo-raro/);
    });

    it('422 datos_invalidos: muestra los motivos del servidor, acotados (3 y 200 caracteres)', () => {
      const e = errorUi(
        falla(422, {
          codigo: 'core.datos_invalidos',
          detalle: [
            { campo: 'a', mensaje: 'Uno.' },
            { campo: 'b', mensaje: 'Dos.' },
            { campo: 'c', mensaje: 'Tres.' },
            { campo: 'd', mensaje: 'Cuatro.' },
            { campo: 'e', mensaje: 'x'.repeat(201) },
          ],
        }),
      );
      expect(e.mensaje).toContain('Uno. Dos. Tres.');
      expect(e.mensaje).not.toContain('Cuatro.');
      expect(e.mensaje).not.toContain('xxxx');
    });

    it('403 permiso denegado, 0 sin red, 401 sesión, 500 y errores no HTTP: textos fijos y sin internos', () => {
      expect(errorUi(falla(403, { codigo: 'core.permiso.denegado' }))).toMatchObject({
        clase: 'permiso',
        mensaje: MENSAJE_SIN_PERMISO,
      });
      expect(errorUi(falla(0))).toMatchObject({ clase: 'sin-red', mensaje: MENSAJE_SIN_RED });
      expect(errorUi(falla(401)).clase).toBe('sesion');
      const interno = errorUi(
        falla(500, {
          tipo: 'error-interno',
          codigo: 'ERR-INTERNO',
          mensaje: 'NullReference en Foo.cs:12',
          correlacion: 'c1f0',
        }),
      );
      expect(interno).toMatchObject({ clase: 'servidor', mensaje: MENSAJE_SERVIDOR });
      expect(JSON.stringify(interno)).not.toMatch(/NullReference|Foo\.cs|c1f0/);
      expect(errorUi(new Error('boom')).mensaje).toBe(MENSAJE_SERVIDOR);
    });

    it('las llamadas nunca lanzan: el fallo vuelve como { ok: false, error }', async () => {
      const { api, ctl } = preparar();
      const p = api.editarUsuario(ID, 'x', 1);
      ctl
        .expectOne(`${BASE}/usuarios/${ID}`)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
      const r = await p;
      expect(r.ok).toBe(false);
      if (!r.ok) expect(r.error.recargar).toBe(true);
    });
  }
});

describe('Contrato de IT-015 en el cliente (IT-019, criterio 3)', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('alta sin contraseña: el cuerpo es exactamente { nombreAcceso, nombre } y el 201 trae la temporal', async () => {
    const { api, ctl } = preparar();
    const p = api.crearUsuario({ nombreAcceso: 'dora', nombre: 'Dora Luna' });
    const q = ctl.expectOne(`${BASE}/usuarios`);
    expect(q.request.body).toEqual({ nombreAcceso: 'dora', nombre: 'Dora Luna' });
    expect(Object.keys(q.request.body as object).sort()).toEqual(['nombre', 'nombreAcceso']);
    q.flush(
      {
        id: ID,
        nombreAcceso: 'dora',
        nombre: 'Dora Luna',
        contrasenaTemporal: 'x7Kq2mPa',
        venceEn: '2026-12-02T10:00:00Z',
      },
      { status: 201, statusText: 'Created' },
    );
    const r = await p;
    expect(r.ok && r.valor.contrasenaTemporal).toBe('x7Kq2mPa');
  });

  it('422 alcance_excede_el_propio tiene su texto propio', () => {
    preparar();
    const e = errorUi(falla(422, { codigo: 'core.asignacion.alcance_excede_el_propio' }));
    expect(e.clase).toBe('regla');
    expect(e.mensaje).toBe('No puedes asignar un alcance mayor que el tuyo.');
  });
});
