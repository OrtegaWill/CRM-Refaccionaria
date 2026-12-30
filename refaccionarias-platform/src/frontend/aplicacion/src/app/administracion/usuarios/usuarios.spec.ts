import { FilasServicio } from '@ui/pesados';
import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Banderas } from '@nucleo';
import { Usuario } from '@nucleo/administracion';
import { NotificacionServicio } from '@ui';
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
  configurar,
  contieneTexto,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../../pruebas/aplicacion';
import { Usuarios } from './usuarios';

const LISTA = `${API}/core/usuarios`;
const ANA: Usuario = {
  id: 'u-1',
  organizacionId: 'org-1',
  nombreAcceso: 'ana',
  nombre: 'Ana Pérez',
  estado: 'activo',
  debeCambiarContrasena: false,
  version: 3,
};
const BETO: Usuario = {
  id: 'u-2',
  organizacionId: 'org-1',
  nombreAcceso: 'beto',
  nombre: 'Beto Ruiz',
  estado: 'bloqueado',
  debeCambiarContrasena: false,
  version: 1,
};
const CARLA: Usuario = {
  ...ANA,
  id: 'u-3',
  nombreAcceso: 'carla',
  nombre: 'Carla Soto',
  estado: 'desactivado',
  version: 8,
};

const pagina = (datos: Usuario[], total = datos.length, numero = 1) => ({
  datos,
  pagina: numero,
  tamano: 50,
  total,
});

async function montar(banderas: Partial<Banderas> = {}, permisos = PERMISOS_DE_ADMINISTRACION) {
  const ctl = configurar([], { banderas });
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Usuarios);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function conLista(banderas: Partial<Banderas> = {}, datos: Usuario[] = [ANA, BETO, CARLA]) {
  const m = await montar(banderas);
  m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina(datos));
  // Diseño 2026-12: los indicadores de arriba cuentan los usuarios activos con su propia consulta (tamano=1).
  m.ctl
    .match((r) => r.url.startsWith(LISTA) && r.params.get('tamano') === '1')
    .forEach((r) => r.flush(pagina([], datos.length)));
  await asentar(m.f);
  return m;
}

/** Abre la ficha de un usuario con su botón y responde lo que la ficha pide al abrirse. */
async function abrirFicha(
  { f, ctl, el }: { f: ComponentFixture<Usuarios>; ctl: HttpTestingController; el: HTMLElement },
  usuario: Usuario,
  asignaciones: object[] = [],
) {
  boton(el, `Abrir a ${usuario.nombre}`)?.click();
  await asentar(f);
  ctl.expectOne(`${LISTA}/${usuario.id}/asignaciones`).flush(asignaciones);
  ctl
    .expectOne(`${LISTA}/${usuario.id}/accesos?pagina=1&tamano=20`)
    .flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
  await asentar(f);
  // Con los permisos de roles y sucursales la ficha trae los catálogos para asignar.
  ctl.expectOne(`${API}/core/roles?pagina=1&tamano=200`).flush({
    datos: [
      { id: 'r-1', empresaId: null, nombre: 'Cajero', esSemilla: true, version: 1 },
      { id: 'r-2', empresaId: 'e-1', nombre: 'Gerente', esSemilla: false, version: 1 },
    ],
    pagina: 1,
    tamano: 200,
    total: 2,
  });
  ctl.expectOne(`${API}/core/sucursales?pagina=1&tamano=200`).flush({
    datos: [
      {
        id: 's-1',
        empresaId: 'e-1',
        codigo: 'CEN',
        nombre: 'Centro',
        estado: 'activa',
        version: 1,
      },
    ],
    pagina: 1,
    tamano: 200,
    total: 1,
  });
  ctl.expectOne(`${API}/core/empresas`).flush({
    datos: [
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
    ],
    pagina: 1,
    tamano: 50,
    total: 1,
  });
  await asentar(f);
}

const ficha = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement | null;
const filas = (el: HTMLElement) => Array.from(el.querySelectorAll('.cuerpo [role="row"]'));

/**
 * Los archivos de prueba comparten el navegador simulado (el constructor de Angular corre Vitest sin aislarlos).
 * Si uno anterior usó un diario de envíos, la identidad de pestaña sigue viva y cada 5 s reescribe su marca
 * `pestana.viva.*`, también entre una limpieza y una aserción de almacenamiento vacío (IT-354). `pagehide` es
 * su propia despedida: detiene ese reloj y borra la marca.
 */
const apagarLatidoDeOtrasPruebas = () => window.dispatchEvent(new Event('pagehide'));

/** Los cierres de quien descarta. */
const esc = () =>
  (document.querySelector('.ui-dialogo') as HTMLElement).dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }),
  );
const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const responder = (texto: string) => boton(alerta() as HTMLElement, texto)?.click();

describe('Usuarios (IT-016, alcance 2; SPEC-CORE-001 §11)', () => {
  let restaurar: () => void;
  beforeEach(() => {
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    sessionStorage.clear();
    localStorage.clear();
  });

  describe('lista paginada con búsqueda y filtro por estado (criterio 2)', () => {
    it('pide la primera página con ?pagina=1&tamano=50, sin estado, y pinta las filas', async () => {
      const { el } = await conLista();
      expect(filas(el)).toHaveLength(3);
      expect(el.textContent).toContain('Ana Pérez');
      expect(el.textContent).toContain('Bloqueado');
      expect(el.querySelector('[data-resumen]')?.textContent).toContain(
        'Página 1 de 1 · 3 usuarios',
      );
    });

    it('el filtro por estado vuelve a pedir ?estado= y regresa a la página 1', async () => {
      const { f, ctl, el } = await conLista();
      const radios = Array.from(el.querySelectorAll<HTMLElement>('[role="radio"]'));
      radios.find((r) => r.textContent?.includes('Bloqueados'))?.click();
      await asentar(f);
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50&estado=bloqueado`).flush(pagina([BETO]));
      await asentar(f);
      expect(filas(el)).toHaveLength(1);
    });

    it('la paginación manda ?pagina=2 y no pasa del último número', async () => {
      const { f, ctl, el } = await conLista({}, [ANA]);
      // 120 usuarios en total: 3 páginas de 50.
      boton(el, 'Siguiente')?.click();
      await asentar(f);
      // Con un solo usuario y total 1 no hay página 2: no se pide nada.
      ctl.expectNone((r) => r.url.startsWith(LISTA));
    });

    it('con 120 usuarios hay 3 páginas; Siguiente pide la 2 y Anterior vuelve a la 1', async () => {
      const m = await montar();
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA], 120));
      await asentar(m.f);
      expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('Página 1 de 3');
      boton(m.el, 'Siguiente')?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=2&tamano=50`).flush(pagina([BETO], 120, 2));
      await asentar(m.f);
      expect(m.el.querySelector('[data-resumen]')?.textContent).toContain('Página 2 de 3');
      boton(m.el, 'Anterior')?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA], 120));
    });

    it('D9: la paginación ofrece Primero, Anterior, Siguiente y Último, como el resto de las listas', async () => {
      const m = await montar();
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA], 120));
      await asentar(m.f);
      const el = m.el;
      for (const b of ['data-primero', 'data-anterior', 'data-siguiente', 'data-ultimo'])
        expect(el.querySelector(`[${b}]`), b).not.toBeNull();
    });

    it('la búsqueda filtra la página mostrada por nombre o acceso, sin acentos, y no pide nada', async () => {
      const { f, ctl, el } = await conLista();
      escribir(el.querySelector('ui-busqueda input'), 'PEREZ');
      await asentar(f);
      expect(filas(el)).toHaveLength(1);
      expect(el.textContent).toContain('Ana Pérez');
      escribir(el.querySelector('ui-busqueda input'), 'beto');
      await asentar(f);
      expect(filas(el)).toHaveLength(1);
      expect(el.textContent).toContain('Beto Ruiz');
      ctl.expectNone((r) => r.url.startsWith(LISTA));
    });

    it('sin coincidencias ofrece quitar los filtros (la siguiente acción)', async () => {
      const { f, el } = await conLista();
      escribir(el.querySelector('ui-busqueda input'), 'zzz');
      await asentar(f);
      expect(filas(el)).toHaveLength(0);
      expect(el.textContent).toContain('Ningún usuario coincide');
      boton(el, 'Quitar filtros')?.click();
      await asentar(f);
      expect(filas(el)).toHaveLength(3);
    });

    it('sin el permiso core.usuario.administrar no pide nada y lo dice', async () => {
      const { f, ctl, el } = await montar({}, [{ permiso: 'core.rol.administrar', limite: null }]);
      await asentar(f);
      ctl.expectNone((r) => r.url.startsWith(LISTA));
      expect(el.textContent).toContain('No tiene permiso para administrar usuarios');
    });

    it('un error del servidor se muestra sin detalles internos y permite reintentar', async () => {
      const { f, ctl, el } = await montar();
      ctl
        .expectOne(`${LISTA}?pagina=1&tamano=50`)
        .flush(
          { codigo: 'ERR-INTERNO', mensaje: 'NullReference en Foo.cs' },
          { status: 500, statusText: 'x' },
        );
      await asentar(f);
      expect(el.querySelector('[data-error]')?.textContent).toContain('problema del servidor');
      expect(el.textContent).not.toContain('NullReference');
      boton(el, 'Reintentar')?.click();
      await asentar(f);
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
    });
  });

  describe('alta (criterio 2 y 3)', () => {
    async function abrirAlta(banderas: Partial<Banderas>) {
      const m = await conLista(banderas);
      boton(m.el, 'Nuevo usuario')?.click();
      await asentar(m.f);
      return m;
    }

    it('bandera apagada (IT-011): el administrador captura la contraseña y viaja en el POST', async () => {
      const { f, ctl } = await abrirAlta({});
      const d = dialogo() as HTMLElement;
      expect(campoPorEtiqueta(d, 'Contraseña inicial')).not.toBeNull();
      escribir(campoPorEtiqueta(d, 'Nombre'), 'Dora Luna');
      escribir(campoPorEtiqueta(d, 'Nombre de acceso'), 'dora');
      escribir(campoPorEtiqueta(d, 'Contraseña inicial'), 'inicial-123');
      boton(d, 'Crear usuario')?.click();
      await asentar(f);
      const q = ctl.expectOne(LISTA);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({
        nombreAcceso: 'dora',
        nombre: 'Dora Luna',
        contrasena: 'inicial-123',
      });
      q.flush(
        { ...ANA, id: 'u-9', nombreAcceso: 'dora', nombre: 'Dora Luna' },
        { status: 201, statusText: 'Created' },
      );
      await asentar(f);
      expect(dialogo()).toBeNull();
      // La lista se recarga y la contraseña no queda en ninguna parte.
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
      await asentar(f);
      expect(contieneTexto(f.componentInstance, 'inicial-123')).toBe(false);
      expect(document.body.textContent).not.toContain('inicial-123');
    });

    it('valida lo obligatorio sin llamar al servidor', async () => {
      const { f, ctl } = await abrirAlta({});
      boton(dialogo() as HTMLElement, 'Crear usuario')?.click();
      await asentar(f);
      ctl.expectNone(LISTA);
      const texto = (dialogo() as HTMLElement).textContent;
      expect(texto).toContain('Escriba el nombre de la persona.');
      expect(texto).toContain('Escriba el nombre de acceso.');
      expect(texto).toContain('Escriba la contraseña inicial.');
    });

    it('422 contrasena_no_cumple_politica: explica el motivo del detalle y no deja la contraseña en el campo', async () => {
      const { f, ctl } = await abrirAlta({});
      const d = dialogo() as HTMLElement;
      escribir(campoPorEtiqueta(d, 'Nombre'), 'Dora');
      escribir(campoPorEtiqueta(d, 'Nombre de acceso'), 'dora');
      escribir(campoPorEtiqueta(d, 'Contraseña inicial'), 'dora1234');
      boton(d, 'Crear usuario')?.click();
      await asentar(f);
      ctl.expectOne(LISTA).flush(
        {
          tipo: 'regla-negocio',
          codigo: 'core.usuario.contrasena_no_cumple_politica',
          mensaje: 'texto interno',
          detalle: [{ campo: 'contrasena', mensaje: 'contiene-usuario' }],
        },
        { status: 422, statusText: 'Unprocessable' },
      );
      await asentar(f);
      expect(d.textContent).toContain('contiene el nombre de acceso');
      expect(d.textContent).not.toContain('texto interno');
      expect(campoPorEtiqueta(d, 'Contraseña inicial')?.value).toBe('');
    });

    it('bandera encendida (IT-015): no hay campo de contraseña y el POST no la manda', async () => {
      const { f, ctl } = await abrirAlta({ contrasenaInicialGeneradaPorServidor: true });
      const d = dialogo() as HTMLElement;
      expect(campoPorEtiqueta(d, 'Contraseña inicial')).toBeNull();
      escribir(campoPorEtiqueta(d, 'Nombre'), 'Dora Luna');
      escribir(campoPorEtiqueta(d, 'Nombre de acceso'), 'dora');
      boton(d, 'Crear usuario')?.click();
      await asentar(f);
      const q = ctl.expectOne(LISTA);
      expect(q.request.body).toEqual({ nombreAcceso: 'dora', nombre: 'Dora Luna' });
      q.flush(
        {
          ...ANA,
          id: 'u-9',
          nombreAcceso: 'dora',
          contrasenaTemporal: 'Zx9kLm2Q',
          venceEn: '2026-12-03T10:00:00Z',
        },
        { status: 201, statusText: 'Created' },
      );
      await asentar(f);
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
      await asentar(f);
      // La temporal se muestra, con su vencimiento.
      const t = dialogo() as HTMLElement;
      expect(t.querySelector('[data-temporal]')?.textContent).toBe('Zx9kLm2Q');
      expect(t.querySelector('[data-vencimiento]')?.textContent).toMatch(/Vence el/);
    });

    it('criterio 3: la temporal se muestra una sola vez y, cerrado el diálogo, no queda en el DOM, en el estado ni en ningún almacenamiento', async () => {
      apagarLatidoDeOtrasPruebas();
      const { f, ctl } = await abrirAlta({ contrasenaInicialGeneradaPorServidor: true });
      const d = dialogo() as HTMLElement;
      escribir(campoPorEtiqueta(d, 'Nombre'), 'Dora Luna');
      escribir(campoPorEtiqueta(d, 'Nombre de acceso'), 'dora');
      boton(d, 'Crear usuario')?.click();
      await asentar(f);
      ctl
        .expectOne(LISTA)
        .flush(
          { ...ANA, id: 'u-9', contrasenaTemporal: 'Zx9kLm2Q', venceEn: '2026-12-03T10:00:00Z' },
          { status: 201, statusText: 'Created' },
        );
      await asentar(f);
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
      await asentar(f);
      expect(document.body.textContent).toContain('Zx9kLm2Q');
      boton(dialogo() as HTMLElement, 'Listo')?.click();
      await asentar(f);
      expect(dialogo()).toBeNull();
      expect(document.body.textContent).not.toContain('Zx9kLm2Q');
      expect(contieneTexto(f.componentInstance, 'Zx9kLm2Q')).toBe(false);
      const guardado =
        JSON.stringify({ ...localStorage }) +
        JSON.stringify({ ...sessionStorage }) +
        document.cookie;
      expect(guardado).not.toContain('Zx9kLm2Q');
      expect(localStorage.length + sessionStorage.length).toBe(0);
    });

    it('bandera encendida y el servidor no devolvió temporal: avisa cómo darle una contraseña, sin inventarla', async () => {
      const { f, ctl } = await abrirAlta({ contrasenaInicialGeneradaPorServidor: true });
      const d = dialogo() as HTMLElement;
      escribir(campoPorEtiqueta(d, 'Nombre'), 'Dora');
      escribir(campoPorEtiqueta(d, 'Nombre de acceso'), 'dora');
      boton(d, 'Crear usuario')?.click();
      await asentar(f);
      ctl
        .expectOne(LISTA)
        .flush({ ...ANA, id: 'u-9', nombreAcceso: 'dora' }, { status: 201, statusText: 'Created' });
      await asentar(f);
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
      await asentar(f);
      expect(document.querySelector('[data-temporal]')).toBeNull();
      expect(TestBed.inject(NotificacionServicio).actual()?.texto).toContain(
        'restablézcala desde su ficha',
      );
    });

    it('Alt+N abre el alta y Esc la cierra sin llamar al servidor (teclado)', async () => {
      const { f, ctl } = await conLista();
      document.dispatchEvent(
        new KeyboardEvent('keydown', { key: 'n', altKey: true, bubbles: true, cancelable: true }),
      );
      await asentar(f);
      expect(dialogo()).not.toBeNull();
      dialogo()?.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(f);
      expect(dialogo()).toBeNull();
      ctl.expectNone(LISTA);
    });
  });

  describe('ficha del usuario: edición con versión (criterios 2 y 5)', () => {
    it('Enter sobre la fila activa abre la ficha (teclado) y pide sus asignaciones', async () => {
      const { f, ctl, el } = await conLista();
      const rejilla = el.querySelector('[role="grid"]') as HTMLElement;
      rejilla.focus();
      rejilla.dispatchEvent(
        new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }),
      );
      rejilla.dispatchEvent(
        new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }),
      );
      await asentar(f);
      // La fila activa pasó de la primera (al enfocar) a la segunda (flecha abajo).
      expect(ficha()?.textContent).toContain('beto');
      ctl.expectOne(`${LISTA}/u-2/asignaciones`).flush([]);
      // CP-CORE-66: al abrir el detalle con el teclado se ve la sección y pide su primera página.
      expect(ficha()?.textContent).toContain('Historial de accesos');
      ctl
        .expectOne(`${LISTA}/u-2/accesos?pagina=1&tamano=20`)
        .flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
    });

    it('guardar el nombre manda PUT con la versión vigente y la siguiente edición usa la nueva', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      escribir(campoPorEtiqueta(ficha(), 'Nombre'), 'Ana María Pérez');
      await asentar(m.f);
      boton(ficha(), 'Guardar nombre')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/u-1`);
      expect(q.request.method).toBe('PUT');
      expect(q.request.body).toEqual({ nombre: 'Ana María Pérez', version: 3 });
      q.flush({ ...ANA, nombre: 'Ana María Pérez', version: 4 });
      await asentar(m.f);
      escribir(campoPorEtiqueta(ficha(), 'Nombre'), 'Ana M. Pérez');
      await asentar(m.f);
      boton(ficha(), 'Guardar nombre')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${LISTA}/u-1`).request.body).toEqual({
        nombre: 'Ana M. Pérez',
        version: 4,
      });
    });

    it('criterio 5: un 409 de versión obsoleta ofrece recargar, no reenvía nada y no pisa lo de la otra persona', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      escribir(campoPorEtiqueta(ficha(), 'Nombre'), 'Mi nombre');
      await asentar(m.f);
      boton(ficha(), 'Guardar nombre')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/u-1`)
        .flush(
          { tipo: 'conflicto', codigo: 'core.version_obsoleta' },
          { status: 409, statusText: 'Conflict' },
        );
      await asentar(m.f);
      expect(ficha().querySelector('[data-error]')?.textContent).toContain(
        'Recargue para ver la versión vigente',
      );
      // No hay reintento automático.
      m.ctl.expectNone(`${LISTA}/u-1`);
      // Recargar solo LEE; lo de la otra persona es lo que queda en pantalla.
      boton(ficha(), 'Recargar')?.click();
      await asentar(m.f);
      const lectura = m.ctl.expectOne(`${LISTA}/u-1`);
      expect(lectura.request.method).toBe('GET');
      lectura.flush({ ...ANA, nombre: 'Nombre de la otra persona', version: 9 });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1/asignaciones`).flush([]);
      await asentar(m.f);
      expect(campoPorEtiqueta(ficha(), 'Nombre')?.value).toBe('Nombre de la otra persona');
      expect(ficha().querySelector('[data-error]')).toBeNull();
      // Si vuelve a guardar, usa la versión nueva.
      escribir(campoPorEtiqueta(ficha(), 'Nombre'), 'Nombre acordado');
      await asentar(m.f);
      boton(ficha(), 'Guardar nombre')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${LISTA}/u-1`).request.body).toEqual({
        nombre: 'Nombre acordado',
        version: 9,
      });
    });

    it('un 404 dice «no existe o no tienes acceso»', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      escribir(campoPorEtiqueta(ficha(), 'Nombre'), 'Otro');
      await asentar(m.f);
      boton(ficha(), 'Guardar nombre')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/u-1`)
        .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
      await asentar(m.f);
      expect(ficha().querySelector('[data-error]')?.textContent).toContain(
        'No existe o no tienes acceso.',
      );
    });
  });

  describe('cambios de estado con confirmación (criterio 4)', () => {
    const casos: [string, Usuario, string, string][] = [
      ['bloquear', ANA, 'Bloquear', 'bloquear'],
      ['desactivar', ANA, 'Desactivar', 'desactivar'],
      ['desbloquear', BETO, 'Desbloquear', 'desbloquear'],
      ['reactivar', CARLA, 'Reactivar', 'reactivar'],
    ];

    it.each(casos)(
      '%s: cancelar no llama al servidor; confirmar manda POST sin cuerpo',
      async (accion, usuario, etiqueta) => {
        const m = await conLista();
        await abrirFicha(m, usuario);
        (ficha().querySelector(`[data-accion="${accion}"]`) as HTMLElement).click();
        await asentar(m.f);
        expect(document.querySelector('[role="alertdialog"]')).not.toBeNull();
        // Cancelar: nada se llama.
        boton(dialogo() as HTMLElement, 'Cancelar')?.click();
        await asentar(m.f);
        m.ctl.expectNone((r) => r.method === 'POST');
        expect(dialogo()).toBeNull();
        // Confirmar.
        (ficha().querySelector(`[data-accion="${accion}"]`) as HTMLElement).click();
        await asentar(m.f);
        const botones = Array.from((dialogo() as HTMLElement).querySelectorAll('button'));
        botones.find((b) => b.textContent?.trim() === etiqueta)?.click();
        await asentar(m.f);
        const q = m.ctl.expectOne(`${LISTA}/${usuario.id}/${accion}`);
        expect(q.request.method).toBe('POST');
        expect(q.request.body).toBeNull();
        q.flush({ ...usuario, version: usuario.version + 1 });
      },
    );

    it('Esc en la confirmación tampoco llama al servidor', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      (ficha().querySelector('[data-accion="desactivar"]') as HTMLElement).click();
      await asentar(m.f);
      dialogo()?.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(m.f);
      expect(dialogo()).toBeNull();
      m.ctl.expectNone((r) => r.method === 'POST');
    });

    it('409 transición no válida: lo explica sin ofrecer recargar', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      (ficha().querySelector('[data-accion="bloquear"]') as HTMLElement).click();
      await asentar(m.f);
      boton(dialogo() as HTMLElement, 'Bloquear')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/u-1/bloquear`)
        .flush(
          { codigo: 'core.usuario.transicion_invalida' },
          { status: 409, statusText: 'Conflict' },
        );
      await asentar(m.f);
      expect(ficha().querySelector('[data-error]')?.textContent).toContain(
        'no es válida en el estado actual',
      );
      expect(boton(ficha().querySelector('[data-error]') as HTMLElement, 'Recargar')).toBeNull();
    });
  });

  describe('asignaciones (criterios 2 y 4)', () => {
    const ASIGNACION = {
      id: 'a-1',
      usuarioId: 'u-1',
      rolId: 'r-2',
      tipoAlcance: 'sucursal',
      alcanceId: 's-1',
    };

    it('lista las asignaciones con el nombre del rol y de la sucursal', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA, [ASIGNACION]);
      expect(ficha().textContent).toContain('Gerente');
      expect(ficha().textContent).toContain('Sucursal CEN · Centro');
    });

    it('quitar: cancelar no llama al servidor; confirmar manda DELETE y recarga la lista', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA, [ASIGNACION]);
      boton(ficha(), 'Quitar la asignación')?.click();
      await asentar(m.f);
      expect(document.querySelector('[role="alertdialog"]')).not.toBeNull();
      boton(dialogo() as HTMLElement, 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'DELETE');

      boton(ficha(), 'Quitar la asignación')?.click();
      await asentar(m.f);
      Array.from((dialogo() as HTMLElement).querySelectorAll('button'))
        .find((b) => b.textContent?.trim() === 'Quitar')
        ?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/u-1/asignaciones/a-1`);
      expect(q.request.method).toBe('DELETE');
      q.flush(null, { status: 204, statusText: 'No Content' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1/asignaciones`).flush([]);
      await asentar(m.f);
      expect(ficha().querySelector('[data-sin-asignaciones]')).not.toBeNull();
    });

    it('agregar manda rolId, tipoAlcance en camelCase y alcanceId; la empresa y la organización salen de la sesión del servidor', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      // El panel vive en el overlay: se llega a su instancia por el DOM.
      const instancia = componenteDe<{
        rolElegido: { set(v: string): void };
        alcance: { set(v: string): void };
        sucursalElegida: { set(v: string): void };
      }>(ficha().querySelector('app-usuario-detalle') as Element);
      instancia.rolElegido.set('r-2');
      instancia.alcance.set('sucursal');
      instancia.sucursalElegida.set('s-1');
      await asentar(m.f);
      boton(ficha(), 'Agregar asignación')?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/u-1/asignaciones`);
      expect(q.request.method).toBe('POST');
      expect(q.request.body).toEqual({ rolId: 'r-2', tipoAlcance: 'sucursal', alcanceId: 's-1' });
      q.flush(ASIGNACION, { status: 201, statusText: 'Created' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1/asignaciones`).flush([ASIGNACION]);

      instancia.rolElegido.set('r-1');
      instancia.alcance.set('empresa');
      await asentar(m.f);
      boton(ficha(), 'Agregar asignación')?.click();
      await asentar(m.f);
      expect(m.ctl.expectOne(`${LISTA}/u-1/asignaciones`).request.body).toEqual({
        rolId: 'r-1',
        tipoAlcance: 'empresa',
        alcanceId: 'e-1',
      });
    });

    it('sin elegir rol no llama al servidor y lo pide', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      boton(ficha(), 'Agregar asignación')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.method === 'POST');
      expect(ficha().textContent).toContain('Elija el rol que se va a asignar.');
    });

    it('sin los permisos de Roles y Sucursales no ofrece asignar ni pide los catálogos', async () => {
      const ctl = configurar();
      await conSesion(ctl, [{ permiso: 'core.usuario.administrar', limite: null }]);
      const f = TestBed.createComponent(Usuarios);
      f.detectChanges();
      ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
      await asentar(f);
      boton(f.nativeElement, 'Abrir a Ana Pérez')?.click();
      await asentar(f);
      ctl.expectOne(`${LISTA}/u-1/asignaciones`).flush([]);
      ctl
        .expectOne(`${LISTA}/u-1/accesos?pagina=1&tamano=20`)
        .flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
      await asentar(f);
      ctl.expectNone((r) => r.url.includes('/core/roles') || r.url.includes('/core/sucursales'));
      expect(ficha().querySelector('[data-sin-permiso-asignar]')).not.toBeNull();
      expect(boton(ficha(), 'Agregar asignación')).toBeNull();
    });
  });

  describe('restablecer contraseña (IT-015, detrás de la bandera; criterio 3 y 4)', () => {
    it('con la bandera apagada no se ofrece', async () => {
      const m = await conLista();
      await abrirFicha(m, ANA);
      expect(ficha().querySelector('[data-accion="restablecer"]')).toBeNull();
    });

    it('cancelar no llama al servidor; confirmar manda POST, muestra la temporal con su vencimiento y recarga al usuario', async () => {
      const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
      await abrirFicha(m, ANA);
      (ficha().querySelector('[data-accion="restablecer"]') as HTMLElement).click();
      await asentar(m.f);
      boton(dialogo() as HTMLElement, 'Cancelar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.url.includes('restablecer-contrasena'));

      (ficha().querySelector('[data-accion="restablecer"]') as HTMLElement).click();
      await asentar(m.f);
      Array.from((dialogo() as HTMLElement).querySelectorAll('button'))
        .find((b) => b.textContent?.trim() === 'Restablecer')
        ?.click();
      await asentar(m.f);
      const q = m.ctl.expectOne(`${LISTA}/u-1/restablecer-contrasena`);
      expect(q.request.method).toBe('POST');
      q.flush({ contrasenaTemporal: 'Qw7rTy4P', venceEn: '2026-12-03T10:00:00Z' });
      await asentar(m.f);
      // El usuario se vuelve a leer: la versión cambió en el servidor.
      m.ctl.expectOne(`${LISTA}/u-1`).flush({ ...ANA, debeCambiarContrasena: true, version: 4 });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1/asignaciones`).flush([]);
      await asentar(m.f);
      const t = dialogo() as HTMLElement;
      expect(t.querySelector('[data-temporal]')?.textContent).toBe('Qw7rTy4P');
      expect(t.querySelector('[data-vencimiento]')?.textContent).toMatch(/Vence el/);

      // Una sola vez: al cerrar no queda en el DOM, en el estado de la ficha ni en el almacenamiento.
      boton(t, 'Listo')?.click();
      await asentar(m.f);
      expect(document.body.textContent).not.toContain('Qw7rTy4P');
      const instancia = componenteDe<object>(
        ficha().querySelector('app-usuario-detalle') as Element,
      );
      expect(contieneTexto(instancia, 'Qw7rTy4P')).toBe(false);
      expect(contieneTexto(m.f.componentInstance, 'Qw7rTy4P')).toBe(false);
      expect(
        JSON.stringify({ ...localStorage }) +
          JSON.stringify({ ...sessionStorage }) +
          document.cookie,
      ).not.toContain('Qw7rTy4P');
    });

    it('Esc también la descarta: cerrar de cualquier forma la borra', async () => {
      const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
      await abrirFicha(m, ANA);
      (ficha().querySelector('[data-accion="restablecer"]') as HTMLElement).click();
      await asentar(m.f);
      Array.from((dialogo() as HTMLElement).querySelectorAll('button'))
        .find((b) => b.textContent?.trim() === 'Restablecer')
        ?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${LISTA}/u-1/restablecer-contrasena`)
        .flush({ contrasenaTemporal: 'Hh5jKl8M', venceEn: '2026-12-03T10:00:00Z' });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1`).flush({ ...ANA, version: 4 });
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1/asignaciones`).flush([]);
      await asentar(m.f);
      expect(document.body.textContent).toContain('Hh5jKl8M');
      dialogo()?.dispatchEvent(
        new KeyboardEvent('keydown', {
          key: 'Escape',
          keyCode: 27,
          bubbles: true,
          cancelable: true,
        }),
      );
      await asentar(m.f);
      expect(document.body.textContent).not.toContain('Hh5jKl8M');
    });

    it('422 de política al restablecer: se explica con el motivo y no se muestra ninguna temporal', async () => {
      const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
      await abrirFicha(m, ANA);
      (ficha().querySelector('[data-accion="restablecer"]') as HTMLElement).click();
      await asentar(m.f);
      Array.from((dialogo() as HTMLElement).querySelectorAll('button'))
        .find((b) => b.textContent?.trim() === 'Restablecer')
        ?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/u-1/restablecer-contrasena`).flush(
        {
          codigo: 'core.usuario.contrasena_no_cumple_politica',
          detalle: [{ campo: 'contrasena', mensaje: 'comun' }],
        },
        { status: 422, statusText: 'x' },
      );
      await asentar(m.f);
      expect(ficha().querySelector('[data-error]')?.textContent).toContain('demasiado común');
      expect(document.querySelector('[data-temporal]')).toBeNull();
    });
  });

  describe('accesibilidad (criterio 7)', () => {
    it('axe sin violaciones en la lista, la ficha, el alta y las confirmaciones', async () => {
      const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
      expect(await violacionesAxe(m.el)).toEqual([]);

      await abrirFicha(m, ANA, [
        { id: 'a-1', usuarioId: 'u-1', rolId: 'r-2', tipoAlcance: 'sucursal', alcanceId: 's-1' },
      ]);
      expect(await violacionesAxe(ficha())).toEqual([]);

      (ficha().querySelector('[data-accion="desactivar"]') as HTMLElement).click();
      await asentar(m.f);
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
      boton(dialogo() as HTMLElement, 'Cancelar')?.click();
      await asentar(m.f);
    });

    it('axe sin violaciones en el alta con errores y en el diálogo de la temporal', async () => {
      const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
      boton(m.el, 'Nuevo usuario')?.click();
      await asentar(m.f);
      boton(dialogo() as HTMLElement, 'Crear usuario')?.click();
      await asentar(m.f);
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre'), 'Dora');
      escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de acceso'), 'dora');
      boton(dialogo() as HTMLElement, 'Crear usuario')?.click();
      await asentar(m.f);
      m.ctl
        .expectOne(LISTA)
        .flush(
          { ...ANA, id: 'u-9', contrasenaTemporal: 'Zx9kLm2Q', venceEn: '2026-12-03T10:00:00Z' },
          { status: 201, statusText: 'Created' },
        );
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
      await asentar(m.f);
      expect(await violacionesAxe(dialogo() as HTMLElement)).toEqual([]);
      void capa;
    });
  });

  describe('catálogos de la ficha con más de 200 registros (IT-016, revisión)', () => {
    const rol = (n: number) => ({
      id: `r-${n}`,
      empresaId: 'e-1',
      nombre: `Rol ${n}`,
      esSemilla: false,
      version: 1,
    });
    const suc = (n: number) => ({
      id: `s-${n}`,
      empresaId: 'e-1',
      codigo: `S${n}`,
      nombre: `Sucursal ${n}`,
      estado: 'activa',
      version: 1,
    });
    const pag = (datos: object[], numero: number, total: number) => ({
      datos,
      pagina: numero,
      tamano: 200,
      total,
    });

    async function abrir() {
      const m = await conLista();
      boton(m.el, `Abrir a ${ANA.nombre}`)?.click();
      await asentar(m.f);
      m.ctl.expectOne(`${LISTA}/${ANA.id}/asignaciones`).flush([]);
      await asentar(m.f);
      return m;
    }

    it('con 250 roles y 201 sucursales recorre las páginas hasta completar el catálogo', async () => {
      const m = await abrir();
      m.ctl.expectOne(`${API}/core/roles?pagina=1&tamano=200`).flush(
        pag(
          Array.from({ length: 200 }, (_, n) => rol(n)),
          1,
          250,
        ),
      );
      m.ctl.expectOne(`${API}/core/sucursales?pagina=1&tamano=200`).flush(
        pag(
          Array.from({ length: 200 }, (_, n) => suc(n)),
          1,
          201,
        ),
      );
      m.ctl.expectOne(`${API}/core/empresas`).flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
      await asentar(m.f);
      m.ctl.expectOne(`${API}/core/roles?pagina=2&tamano=200`).flush(
        pag(
          Array.from({ length: 50 }, (_, n) => rol(200 + n)),
          2,
          250,
        ),
      );
      m.ctl.expectOne(`${API}/core/sucursales?pagina=2&tamano=200`).flush(pag([suc(200)], 2, 201));
      await asentar(m.f);
      m.ctl.expectNone((r) => r.url.includes('pagina=3'));
      const texto = ficha().textContent ?? '';
      expect(texto).not.toContain('No se pudo');
    });

    it('si falla una página del catálogo lo avisa en vez de dejarlo incompleto sin decirlo', async () => {
      const m = await abrir();
      m.ctl.expectOne(`${API}/core/roles?pagina=1&tamano=200`).flush(
        pag(
          Array.from({ length: 200 }, (_, n) => rol(n)),
          1,
          250,
        ),
      );
      m.ctl.expectOne(`${API}/core/sucursales?pagina=1&tamano=200`).flush(pag([suc(1)], 1, 1));
      m.ctl.expectOne(`${API}/core/empresas`).flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
      await asentar(m.f);
      m.ctl
        .expectOne(`${API}/core/roles?pagina=2&tamano=200`)
        .flush({}, { status: 500, statusText: 'Error' });
      await asentar(m.f);
      expect(ficha().querySelector('[data-error], ui-aviso')?.textContent).toContain('problema');
    });
  });

  it('IT-335, F3: con el alta en vuelo, Esc y «Cancelar» no cierran sin confirmar; al responder sale la temporal', async () => {
    const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
    boton(m.el, 'Nuevo usuario')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre'), 'Persona Ficticia');
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de acceso'), 'ficticia');
    boton(dialogo() as HTMLElement, 'Crear usuario')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    for (const cerrar of [esc, () => boton(capa(), 'Cancelar')?.click()]) {
      cerrar();
      await asentar(m.f);
      expect(alerta()?.textContent).toContain('contraseña temporal no se mostrará');
      responder('Cancelar');
      await asentar(m.f);
      expect(capa().querySelector('app-usuario-nuevo')).not.toBeNull();
    }
    q.flush({
      ...ANA,
      id: 'u-9',
      nombreAcceso: 'ficticia',
      contrasenaTemporal: 'T'.repeat(12),
      venceEn: '2026-12-06T10:00:00-06:00',
    });
    await asentar(m.f);
    expect(capa().textContent).toContain('Contraseña temporal de ficticia');
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
  });

  it('IT-339: el alta en vuelo cerrada sin confirmar vuelve a leer la lista', async () => {
    const m = await conLista({ contrasenaInicialGeneradaPorServidor: true });
    boton(m.el, 'Nuevo usuario')?.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre'), 'Persona Ficticia');
    escribir(campoPorEtiqueta(dialogo() as HTMLElement, 'Nombre de acceso'), 'ficticia');
    boton(dialogo() as HTMLElement, 'Crear usuario')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(LISTA);
    esc();
    await asentar(m.f);
    responder('Cerrar sin confirmar');
    await asentar(m.f);
    expect(capa().querySelector('app-usuario-nuevo')).toBeNull();
    m.ctl.expectOne(`${LISTA}?pagina=1&tamano=50`).flush(pagina([ANA]));
    q.flush(
      { ...ANA, id: 'u-9', nombreAcceso: 'ficticia' },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
  });

  it('IT-514: el tamaño de página sale del interruptor «Ver 50 filas»: ajustado pide lo que cabe, encendido 50', async () => {
    const m = await conLista();
    const el = m.f.nativeElement as HTMLElement;
    expect(el.querySelector('ui-interruptor-filas [data-ver-50]')).not.toBeNull();
    TestBed.inject(FilasServicio).ver50.set(false); // diseño 2026-12: encendido por omisión
    TestBed.inject(FilasServicio).ajustarA(38 + 13 * 36);
    m.f.detectChanges();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=13`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
    (el.querySelector('[data-ver-50]') as HTMLInputElement).click();
    m.f.detectChanges();
    m.ctl
      .expectOne(`${LISTA}?pagina=1&tamano=50`)
      .flush({ datos: [], pagina: 1, tamano: 50, total: 0 });
    await asentar(m.f);
  });
});
