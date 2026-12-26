import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { vi } from 'vitest';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  PERMISOS_DE_ADMINISTRACION,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  conSesionConPc,
  configurar,
  configurarConPc,
  escribir,
  identidadDePrueba,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { Licencia } from './licencia/licencia';
import { Pcs } from './pcs/pcs';
import { Roles } from './roles/roles';
import { Usuarios } from './usuarios/usuarios';

/**
 * Teclado completo en Administración: alta de usuario, asignar rol, rol nuevo, PC nueva, código de PC y licencia
 * (IT-951; SPEC-CORE-001, SPEC-SYN-001; diseno-interfaz.md §7 y §9, NFR-USA-01). Patrón de `ventas/teclado.spec.ts`.
 * Equivalencia, no verificación directa: jsdom no simula Enter sobre un botón ni el recorrido con Tab; (a) «se abre con
 * Enter» queda garantizado por ser un BUTTON nativo, (b) el orden de Tab se verifica como orden del DOM y (c) Enter es el
 * evento `submit` del formulario (o el clic del botón nativo donde no hay formulario). Sin esperas fijas: el foco y las
 * respuestas se esperan por estado. Datos ficticios; sin cambios de producto.
 *
 * HALLAZGO DE PRODUCTO (no corregido aquí): ninguna escritura de Administración manda `Idempotency-Key` hoy (los
 * servicios de `@nucleo/administracion` y `@nucleo/dispositivo` no la ponen). El doble envío lo detiene la guardia de
 * envío del componente, y eso es lo que se verifica; la clave se exigiría con `claveIdempotente: true` cuando exista.
 */
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), textarea:not([disabled]), select:not([disabled]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const TOPE = 30000;
const USUARIOS = `${API}/core/usuarios`;
const ROLES = `${API}/core/roles`;
const PCS = `${API}/syn/dispositivos`;
const LICENCIA = `${API}/core/licencia`;
const ARCHIVO = 'documento-ficticio.firma-ficticia';
const CODIGO = '48215937';

interface Montaje {
  f: ComponentFixture<unknown>;
  ctl: HttpTestingController;
  el: HTMLElement;
}

interface Caso {
  nombre: string;
  montar(): Promise<Montaje>;
  /** Botón nativo que abre el formulario (y recibe el foco al cerrar con Esc). Sin él, el formulario ya está a la vista. */
  abridor?: (m: Montaje) => HTMLElement | null;
  /** Responde lo que el formulario pide al abrirse. */
  alAbrir?(m: Montaje): Promise<void>;
  contenedor(m: Montaje): HTMLElement | null;
  /** Captura lo mínimo para que el envío salga. */
  llenar(m: Montaje): Promise<void>;
  envio(contenedor: HTMLElement): HTMLElement | null;
  escritura: { metodo: string; url: string };
  verificar(cuerpo: unknown): void;
  claveIdempotente?: boolean;
  /**
   * DEFECTO DE PRODUCTO (reportado en IT-951, no corregido aquí): en la propuesta de licencia «Confirmar e instalar» va
   * ANTES de «Cancelar» en el orden de Tab. Mientras no se corrija, la prueba exige ese orden exacto; al corregirlo
   * fallará y habrá que quitar este campo para que rija la regla general (envío último).
   */
  envioAntesDeCancelarConocido?: boolean;
}

const enSuperposicion = () =>
  capa().querySelector('.ui-dialogo, .ui-panel-lateral') as HTMLElement | null;
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
const clave = (q: { request: { headers: { get(n: string): string | null } } }) =>
  q.request.headers.get('Idempotency-Key');
const pagina = (datos: object[], tamano = 50) => ({
  datos,
  pagina: 1,
  tamano,
  total: datos.length,
});
const sinTabindexPositivo = (controles: HTMLElement[]) =>
  controles.every((x) => Number(x.getAttribute('tabindex') ?? 0) <= 0);
const envioDe = (c: HTMLElement) => c.querySelector<HTMLElement>('button[type="submit"]');

// ---- Usuarios: alta y asignación ----
const ANA = {
  id: 'u-1',
  organizacionId: 'org-1',
  nombreAcceso: 'ana',
  nombre: 'Ana Pérez',
  estado: 'activo',
  debeCambiarContrasena: false,
  version: 3,
};
async function montarUsuarios(): Promise<Montaje> {
  const ctl = configurar([], { banderas: {} });
  await conSesion(ctl, PERMISOS_DE_ADMINISTRACION);
  const f = TestBed.createComponent(Usuarios);
  f.detectChanges();
  ctl.expectOne(`${USUARIOS}?pagina=1&tamano=50`).flush(pagina([ANA]));
  ctl
    .match((r) => r.url.startsWith(USUARIOS) && r.params.get('tamano') === '1')
    .forEach((r) => r.flush({ ...pagina([], 1), total: 1 }));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function alAbrirFicha(m: Montaje): Promise<void> {
  await asentar(m.f);
  m.ctl.expectOne(`${USUARIOS}/u-1/asignaciones`).flush([]);
  m.ctl
    .expectOne(`${USUARIOS}/u-1/accesos?pagina=1&tamano=20`)
    .flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
  await asentar(m.f);
  m.ctl.expectOne(`${ROLES}?pagina=1&tamano=200`).flush(
    pagina(
      [
        { id: 'r-1', empresaId: null, nombre: 'Cajero', esSemilla: true, version: 1 },
        { id: 'r-2', empresaId: 'e-1', nombre: 'Gerente', esSemilla: false, version: 1 },
      ],
      200,
    ),
  );
  m.ctl.expectOne(`${API}/core/sucursales?pagina=1&tamano=200`).flush(
    pagina(
      [
        {
          id: 's-1',
          empresaId: 'e-1',
          codigo: 'CEN',
          nombre: 'Centro',
          estado: 'activa',
          version: 1,
        },
      ],
      200,
    ),
  );
  m.ctl.expectOne(`${API}/core/empresas`).flush(
    pagina([
      {
        id: 'e-1',
        organizacionId: 'org-1',
        razonSocial: 'X',
        identificadorFiscal: 'Y',
        moneda: 'MXN',
        zonaHoraria: 'z',
        preciosConImpuesto: true,
        activo: true,
        version: 1,
      },
    ]),
  );
  await asentar(m.f);
}

// ---- Roles ----
const CATALOGO = [
  { codigo: 'ven.venta.crear', modulo: 'ven', descripcion: 'Crear ventas', admiteLimite: false },
];
async function montarRoles(): Promise<Montaje> {
  const ctl = configurar();
  await conSesion(ctl, PERMISOS_DE_ADMINISTRACION);
  const f = TestBed.createComponent(Roles);
  f.detectChanges();
  ctl.expectOne(`${ROLES}?pagina=1&tamano=50`).flush(pagina([]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

// ---- PCs ----
const PENDIENTE = {
  id: 'pc-4',
  nombre: 'Taller 1',
  tipo: 'taller',
  estado: 'pendiente',
  sucursalId: 'suc-1',
  descripcion: { navegador: 'Chrome 130', sistema: 'Windows' },
  version: 1,
  activadaEn: null,
  ultimaActividadEn: null,
};
async function montarPcs(): Promise<Montaje> {
  vi.stubGlobal('isSecureContext', true);
  const { ctl } = await configurarConPc(await identidadDePrueba('pc-propia'));
  await conSesionConPc(ctl, [{ permiso: 'syn.dispositivo.administrar', limite: null }]);
  const f = TestBed.createComponent(Pcs);
  f.detectChanges();
  ctl.expectOne(`${PCS}?pagina=1&tamano=50`).flush(pagina([PENDIENTE]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

// ---- Licencia ----
const DERECHO = {
  tipo: 'limite',
  codigo: 'pcs',
  alcance: { nivel: 'sucursal', id: 'suc-1' },
  valor: 5,
  usado: 3,
  modalidad: 'renta',
  desde: '2030-01-01',
  hasta: '2030-02-01',
  graciaDias: 0,
  estado: 'vigente',
};
const LICENCIA_ACTUAL = {
  estado: 'activa',
  numero: 7,
  organizacion: 'org-de-prueba',
  derechos: [DERECHO],
  avisos: [],
  reloj: {
    lectura: 'normal',
    fechaEfectiva: '2030-01-20',
    ultimaHoraConfiable: '2030-01-01T00:00:00Z',
    mayorHoraVista: null,
    diasOperados: 12,
    dudoso: false,
  },
  contacto: 'Contacto ficticio',
};
async function montarLicencia(): Promise<Montaje> {
  const ctl = configurar([], { banderas: { core002: true } });
  await conSesion(
    ctl,
    ['core.parametro.editar', 'core.modulo.habilitar'].map((permiso) => ({
      permiso,
      limite: null,
    })),
  );
  const f = TestBed.createComponent(Licencia);
  f.detectChanges();
  ctl.expectOne(LICENCIA).flush(LICENCIA_ACTUAL);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const CASOS: Caso[] = [
  {
    nombre: 'alta de usuario',
    montar: montarUsuarios,
    abridor: (m) => boton(m.el, 'Nuevo usuario'),
    contenedor: enSuperposicion,
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Nombre'), 'Beto Ruiz');
      escribir(campoPorEtiqueta(capa(), 'Nombre de acceso'), 'beto');
      escribir(campoPorEtiqueta(capa(), 'Contraseña inicial'), 'Clave-ficticia-1');
      await asentar(m.f);
    },
    envio: envioDe,
    escritura: { metodo: 'POST', url: USUARIOS },
    verificar: (c) =>
      expect(c).toEqual({
        nombreAcceso: 'beto',
        nombre: 'Beto Ruiz',
        contrasena: 'Clave-ficticia-1',
      }),
  },
  {
    nombre: 'asignar rol a un usuario',
    montar: montarUsuarios,
    abridor: (m) =>
      boton(m.el, 'Abrir a Ana Pérez') ?? m.el.querySelector('[aria-label="Abrir a Ana Pérez"]'),
    alAbrir: alAbrirFicha,
    contenedor: enSuperposicion,
    async llenar(m) {
      const ficha = componenteDe<{
        rolElegido: { set(v: string): void };
        alcance: { set(v: string): void };
      }>(enSuperposicion()!.querySelector('app-usuario-detalle') as Element);
      ficha.rolElegido.set('r-2');
      ficha.alcance.set('empresa');
      await asentar(m.f);
    },
    envio: (c) => boton(c, 'Agregar asignación'),
    escritura: { metodo: 'POST', url: `${USUARIOS}/u-1/asignaciones` },
    verificar: (c) => expect(c).toEqual({ rolId: 'r-2', tipoAlcance: 'empresa', alcanceId: 'e-1' }),
  },
  {
    nombre: 'rol nuevo',
    montar: montarRoles,
    abridor: (m) => boton(m.el, 'Nuevo rol'),
    async alAbrir(m) {
      await asentar(m.f);
      m.ctl.expectOne(`${API}/core/permisos`).flush(CATALOGO);
      await asentar(m.f);
    },
    contenedor: enSuperposicion,
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Nombre del rol'), 'Vendedor');
      await asentar(m.f);
    },
    envio: envioDe,
    escritura: { metodo: 'POST', url: ROLES },
    verificar: (c) => expect(c).toEqual({ nombre: 'Vendedor', permisos: [] }),
  },
  {
    nombre: 'PC nueva',
    montar: montarPcs,
    abridor: (m) => boton(m.el, 'Registrar PC'),
    contenedor: enSuperposicion,
    async llenar(m) {
      escribir(campoPorEtiqueta(capa(), 'Nombre de la PC'), 'Caja 3');
      await elegirOpcion(() => asentar(m.f), capa(), 'Tipo de PC', 'Caja');
    },
    envio: envioDe,
    escritura: { metodo: 'POST', url: PCS },
    verificar: (c) => expect(c).toEqual({ nombre: 'Caja 3', tipo: 'caja' }),
  },
  {
    nombre: 'instalar licencia',
    async montar() {
      const m = await montarLicencia();
      const campo = m.el.querySelector('[data-archivo]') as HTMLInputElement;
      expect(campo.type, 'el archivo se elige con un control nativo').toBe('file');
      Object.defineProperty(campo, 'files', {
        configurable: true,
        value: [new File([ARCHIVO], 'licencia.lic')],
      });
      campo.dispatchEvent(new Event('change'));
      for (let i = 0; i < 4; i++) await asentar(m.f);
      m.ctl.expectOne(`${LICENCIA}/comprobar`).flush({
        numero: 8,
        organizacion: 'org-de-prueba',
        emitidaEn: '2030-01-19T00:00:00Z',
        derechos: [{ ...DERECHO, valor: null, usado: null, hasta: null }],
        contacto: 'Contacto ficticio',
      });
      await asentar(m.f);
      return m;
    },
    contenedor: (m) => m.el.querySelector('[data-propuesta]'),
    async llenar() {
      /* la propuesta ya está comprobada */
    },
    envio: (c) => c.querySelector('[data-instalar]'),
    envioAntesDeCancelarConocido: true,
    escritura: { metodo: 'POST', url: LICENCIA },
    verificar: (c) => expect(c).toBe(ARCHIVO),
  },
];

describe('Teclado completo en Administración (IT-951; diseno-interfaz.md §7 y §9, NFR-USA-01)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    vi.unstubAllGlobals();
    localStorage.clear();
    sessionStorage.clear();
  });

  /** Monta, y si hay botón que abre, lo enfoca, lo pulsa y responde lo que el formulario pide. */
  async function abrir(c: Caso) {
    const m = await c.montar();
    let abridor: HTMLElement | undefined;
    if (c.abridor) {
      const a = c.abridor(m);
      expect(a, `«${c.nombre}»: no hay botón que abra`).not.toBeNull();
      abridor = a!;
      expect(abridor.tagName, 'el botón que abre debe ser un BUTTON nativo').toBe('BUTTON');
      abridor.focus();
      abridor.click();
      await asentar(m.f);
      await c.alAbrir?.(m);
      await asentar(m.f);
    }
    const contenedor = c.contenedor(m);
    expect(contenedor, `«${c.nombre}» no se abrió`).not.toBeNull();
    return { m, abridor, contenedor: contenedor! };
  }

  for (const c of CASOS) {
    it(
      `${c.nombre}: control nativo, sin tabindex positivo, «Cancelar» antes del envío, envío último y axe limpio`,
      async () => {
        const { m, contenedor } = await abrir(c);
        await c.llenar(m);
        const envio = c.envio(contenedor);
        expect(envio, 'no hay botón de envío').not.toBeNull();
        expect(envio!.tagName, 'el envío debe ser un BUTTON nativo').toBe('BUTTON');
        const raiz = envio!.closest('form') ?? contenedor;
        const controles = Array.from(raiz.querySelectorAll<HTMLElement>(FOCALIZABLES));
        expect(controles.length).toBeGreaterThan(1);
        expect(sinTabindexPositivo(controles)).toBe(true);
        expect(raiz.querySelector('[onclick]')).toBeNull();
        const operables = Array.from(
          raiz.querySelectorAll<HTMLElement>(
            'button:not([disabled]):not([role="radio"]), input:not([disabled]), [role="combobox"]',
          ),
        );
        expect(operables.filter((x) => x.getAttribute('tabindex') === '-1')).toEqual([]);
        // M5: el envío es lo último; si hay «Cancelar», va antes que él.
        const cancelar = controles.find((x) => x.textContent?.trim() === 'Cancelar');
        if (c.envioAntesDeCancelarConocido) {
          expect(controles.indexOf(envio!), 'orden conocido: el envío va antes de «Cancelar»').toBe(
            controles.indexOf(cancelar!) - 1,
          );
        } else {
          expect(controles[controles.length - 1], 'el envío debe ser el último de Tab').toBe(envio);
          if (cancelar)
            expect(controles.indexOf(cancelar), '«Cancelar» va antes del envío').toBeLessThan(
              controles.indexOf(envio!),
            );
        }
        expect(await violacionesAxe(contenedor)).toEqual([]);
      },
      TOPE,
    );

    if (c.abridor) {
      it(
        `${c.nombre}: Esc cierra sin escribir y el foco vuelve a quien lo abrió`,
        async () => {
          const { m, abridor, contenedor } = await abrir(c);
          esc(contenedor);
          await vi.waitFor(() => expect(c.contenedor(m), 'sigue abierto tras Esc').toBeNull(), {
            timeout: 10000,
          });
          // M3: el foco vuelve en una tarea posterior; se espera por el estado.
          await vi.waitFor(() => expect(document.activeElement).toBe(abridor), { timeout: 10000 });
          m.ctl.expectNone((r) => r.method !== 'GET');
        },
        TOPE,
      );
    }

    it(
      `${c.nombre}: Enter dos veces produce una sola escritura con lo capturado`,
      async () => {
        const { m, contenedor } = await abrir(c);
        await c.llenar(m);
        const envio = c.envio(contenedor) as HTMLButtonElement;
        const form = envio.closest('form');
        // M1: la segunda pulsación no debe producir otra petición. En el formulario Enter es el evento `submit`; donde no
        // hay formulario es el clic del botón nativo.
        const enter = () => (form ? form.requestSubmit() : envio.click());
        enter();
        enter();
        await asentar(m.f);
        const esperada = (r: { method: string; url: string }) =>
          r.method === c.escritura.metodo && r.url === c.escritura.url;
        const qs = await vi.waitFor(
          () => {
            const hallados = m.ctl.match(esperada);
            expect(hallados.length, 'no salió la escritura').toBeGreaterThan(0);
            return hallados;
          },
          { timeout: 10000 },
        );
        expect(qs, 'Enter doble debe escribir una sola vez').toHaveLength(1);
        const q = qs[0]!;
        c.verificar(q.request.body);
        if (c.claveIdempotente) expect(clave(q), 'falta Idempotency-Key').toBeTruthy();
        q.flush({ codigo: 'x', mensaje: 'x' }, { status: 422, statusText: 'x' });
        await asentar(m.f);
        m.ctl.expectNone(esperada);
        m.ctl.verify();
      },
      TOPE,
    );
  }

  describe('código de activación de una PC (BR-SYN-002)', () => {
    const GENERAR = 'Generar código de Taller 1';
    const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement | null;
    const guardado = (almacen: Storage) =>
      Array.from({ length: almacen.length }, (_, i) => {
        const k = almacen.key(i) as string;
        return `${k}=${almacen.getItem(k)}`;
      }).join('\n');

    async function conCodigo() {
      const m = await montarPcs();
      const abridor = boton(m.el, GENERAR) as HTMLButtonElement;
      expect(abridor.tagName).toBe('BUTTON');
      abridor.focus();
      abridor.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${PCS}/pc-4/codigo`)
        .flush(
          { codigo: CODIGO, venceEn: '2026-12-01T10:15:00Z' },
          { status: 201, statusText: 'x' },
        );
      await asentar(m.f);
      expect(dialogo()?.querySelector('[data-codigo]')?.textContent).toBe(CODIGO);
      return { m, abridor };
    }

    it(
      'control nativo, sin tabindex positivo, «Copiar» antes de «Listo», «Listo» último y axe limpio',
      async () => {
        await conCodigo();
        // El cuerpo del diálogo, sin el botón de cerrar de su encabezado.
        const cuerpo = dialogo()!.querySelector('app-codigo-pc') as HTMLElement;
        const controles = Array.from(cuerpo.querySelectorAll<HTMLElement>(FOCALIZABLES));
        expect(sinTabindexPositivo(controles)).toBe(true);
        const textos = controles.map((x) => x.textContent?.trim());
        expect(textos[textos.length - 1]).toBe('Listo');
        expect(textos.indexOf('Copiar')).toBeLessThan(textos.indexOf('Listo'));
        expect(await violacionesAxe(dialogo()!)).toEqual([]);
      },
      TOPE,
    );

    it(
      'Esc cierra, devuelve el foco a «Generar código» y el código no queda en la pantalla',
      async () => {
        const { m, abridor } = await conCodigo();
        esc(dialogo()!);
        await vi.waitFor(() => expect(dialogo()).toBeNull(), { timeout: 10000 });
        await vi.waitFor(() => expect(document.activeElement).toBe(abridor), { timeout: 10000 });
        expect(document.body.textContent).not.toContain(CODIGO);
        m.ctl.expectNone((r) => r.method !== 'GET');
      },
      TOPE,
    );

    it(
      'M4: el código no queda en sessionStorage ni en localStorage, ni abierto ni cerrado',
      async () => {
        const { m } = await conCodigo();
        for (const almacen of [sessionStorage, localStorage])
          expect(guardado(almacen), 'el código no se guarda').not.toContain(CODIGO);
        boton(dialogo()!, 'Listo')?.click();
        await asentar(m.f);
        expect(dialogo()).toBeNull();
        for (const almacen of [sessionStorage, localStorage])
          expect(guardado(almacen), 'el código no se guarda').not.toContain(CODIGO);
      },
      TOPE,
    );

    it(
      '«Generar código» con Enter dos veces pide un solo código',
      async () => {
        const m = await montarPcs();
        const abridor = boton(m.el, GENERAR) as HTMLButtonElement;
        abridor.click();
        abridor.click();
        await asentar(m.f);
        const q = m.ctl.expectOne(`${PCS}/pc-4/codigo`);
        q.flush({ codigo: 'x', mensaje: 'x' }, { status: 422, statusText: 'x' });
        await asentar(m.f);
        m.ctl.expectNone((r) => r.method === 'POST');
      },
      TOPE,
    );
  });

  it(
    'licencia: la pantalla se lee con teclado, el archivo se elige con control nativo y axe queda limpio',
    async () => {
      const m = await montarLicencia();
      const controles = Array.from(m.el.querySelectorAll<HTMLElement>(FOCALIZABLES));
      expect(sinTabindexPositivo(controles)).toBe(true);
      expect(m.el.querySelector('input[type="file"][data-archivo]')).not.toBeNull();
      expect(await violacionesAxe(m.el)).toEqual([]);
    },
    TOPE,
  );
});
