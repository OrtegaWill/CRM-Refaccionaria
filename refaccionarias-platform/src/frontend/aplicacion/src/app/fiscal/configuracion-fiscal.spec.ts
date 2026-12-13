import { ComponentFixture, TestBed } from '@angular/core/testing';
import { NotificacionServicio, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { ConfiguracionFiscal } from './configuracion-fiscal';
import { FormularioDeReceptor } from './receptor-formulario';
import { estadoDeVigencia, tonoDeVigencia } from './vigencia';

const F = `${API}/fis`;
const TODOS = ['fis.emisor.administrar', 'fis.clave.administrar', 'cat.producto.consultar'];

// Datos inventados: ninguna clave es del SAT ni de un negocio real.
const PREPARACION = {
  lista: false,
  faltantes: [{ codigo: 'emisor', mensaje: 'Capture el emisor.' }],
  ambiente: 'pruebas',
  certificadoVence: null,
  cola: { detenida: false, pendientes: 0, porConfirmar: 0 },
};
const CATALOGOS = {
  versionId: 'v-1',
  nombreArchivo: 'catalogo-ficticio.xls',
  publicadoEn: '2026-01-01',
  catalogos: [],
};
const EMISOR = {
  rfc: 'AAA010101AAA',
  nombre: 'EMPRESA FICTICIA',
  regimenFiscal: 'R-1',
  ambiente: 'pruebas',
  colaDetenida: false,
  version: 3,
};
const CERTIFICADO = {
  id: 'c-1',
  numero: '00000000000000000001',
  rfc: 'AAA010101AAA',
  nombre: 'EMPRESA FICTICIA',
  vigenteDesde: '2020-01-01T00:00:00Z',
  vigenteHasta: '2020-06-01T00:00:00Z',
  estado: 'activo',
  version: 1,
};
const NO_EXISTE = [
  { codigo: 'core.no_existe', mensaje: 'x' },
  { status: 404, statusText: 'x' },
] as const;

async function montar(p: readonly string[] = TODOS) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(ConfiguracionFiscal);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

type Montaje = Awaited<ReturnType<typeof montar>>;

async function preparar(m: Montaje, preparacion: object = PREPARACION) {
  m.ctl.expectOne(`${F}/preparacion`).flush(preparacion);
  m.ctl.expectOne(`${F}/catalogos`).flush(CATALOGOS);
  await asentar(m.f);
}

/** Con el emisor y la sucursal cargados (por omisión, aún sin capturar). */
async function conEmisor(emisor: object | null = null) {
  const m = await montar();
  await preparar(m);
  if (emisor) m.ctl.expectOne(`${F}/emisor`).flush(emisor);
  else m.ctl.expectOne(`${F}/emisor`).flush(...NO_EXISTE);
  m.ctl.expectOne(`${F}/sucursal`).flush(...NO_EXISTE);
  await asentar(m.f);
  return m;
}

async function irA(m: Montaje, pestana: string) {
  const t = Array.from(m.el.querySelectorAll<HTMLElement>('[role="tab"]')).find(
    (x) => x.textContent?.trim() === pestana,
  );
  t!.click();
  await asentar(m.f);
}

const enviar = async (f: ComponentFixture<unknown>, raiz: ParentNode, selector = 'form') => {
  raiz
    .querySelector(selector)!
    .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  await asentar(f);
};

function elegirArchivo(entrada: Element, archivo: File) {
  Object.defineProperty(entrada, 'files', { configurable: true, value: [archivo] });
  entrada.dispatchEvent(new Event('change', { bubbles: true }));
}

describe('Configuración fiscal (IT-068; SPEC-FIS-001 §6.1 puntos 6, 14 y 17; US-FIS-001)', () => {
  afterEach(() => limpiar());

  it('sin permiso lo dice y no pide nada a FIS', async () => {
    const m = await montar(['fis.factura.emitir']);
    expect(m.el.textContent).toContain('No tienes permiso para configurar la facturación');
    m.ctl.expectNone(`${F}/preparacion`);
  });

  it('con solo claves no ofrece emisor ni certificados', async () => {
    const m = await montar(['fis.clave.administrar']);
    await preparar(m);
    const tabs = Array.from(m.el.querySelectorAll('[role="tab"]')).map((t) =>
      t.textContent?.trim(),
    );
    expect(tabs).toEqual(['Claves', 'Unidades', 'Impuestos', 'Formas de pago']);
    m.ctl.expectOne(`${F}/claves-concepto`).flush({ datos: [] });
    m.ctl.expectOne(`${F}/claves-concepto/faltantes`).flush({ faltantes: [] });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Todavía no hay claves asignadas');
  });

  it('SPEC-FIS-001 §6.1 P2: el emisor ofrece pruebas y producción, nunca «Simulado»', async () => {
    const m = await conEmisor();
    expect(boton(m.el, 'Pruebas')).toBeTruthy();
    expect(boton(m.el, 'Producción')).toBeTruthy();
    expect(boton(m.el, 'Simulado')).toBeFalsy();
  });

  it('muestra lo que falta, el ambiente sin validez fiscal y la versión de catálogos; pasa axe', async () => {
    const m = await conEmisor();
    expect(m.el.querySelector('[data-faltantes]')?.textContent).toContain('Capture el emisor.');
    expect(m.el.querySelector('[data-ambiente]')?.textContent).toContain('sin validez fiscal');
    expect(m.el.querySelector('[data-catalogos]')?.textContent).toContain('catalogo-ficticio.xls');
    expect(m.el.textContent).toContain('Todavía no se ha capturado el emisor');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('un fallo al leer el emisor se muestra con reintento', async () => {
    const m = await montar();
    await preparar(m);
    m.ctl.expectOne(`${F}/emisor`).flush({}, { status: 500, statusText: 'x' });
    m.ctl.expectOne(`${F}/sucursal`).flush(...NO_EXISTE);
    await asentar(m.f);
    boton(m.el, 'Reintentar')!.click();
    m.ctl.expectOne(`${F}/emisor`).flush(EMISOR);
    m.ctl.expectOne(`${F}/sucursal`).flush(...NO_EXISTE);
  });

  it('alta del emisor: sin valores precargados, exige todo y manda el cuerpo exacto sin version', async () => {
    const m = await conEmisor();
    expect(campoPorEtiqueta(m.el, 'RFC')!.value).toBe('');
    await enviar(m.f, m.el, 'form[data-emisor]');
    expect(m.el.textContent).toContain('Elige el ambiente.');
    m.ctl.expectNone(`${F}/emisor`);
    escribir(campoPorEtiqueta(m.el, 'RFC'), ' aaa010101aaa ');
    escribir(campoPorEtiqueta(m.el, 'Nombre o razón social'), 'EMPRESA FICTICIA');
    escribir(campoPorEtiqueta(m.el, 'Régimen fiscal'), 'R-1');
    boton(m.el, 'Pruebas')!.click();
    await enviar(m.f, m.el, 'form[data-emisor]');
    const p = m.ctl.expectOne(`${F}/emisor`);
    expect(p.request.body).toEqual({
      rfc: 'AAA010101AAA',
      nombre: 'EMPRESA FICTICIA',
      regimenFiscal: 'R-1',
      ambiente: 'pruebas',
    });
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('si otra persona guardó antes, no reenvía: carga lo vigente', async () => {
    const m = await conEmisor(EMISOR);
    escribir(campoPorEtiqueta(m.el, 'Nombre o razón social'), 'OTRO NOMBRE FICTICIO');
    await enviar(m.f, m.el, 'form[data-emisor]');
    const p = m.ctl.expectOne(`${F}/emisor`);
    expect(p.request.body.version).toBe(3);
    p.flush({ codigo: 'core.version_obsoleta', mensaje: 'x' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl.expectNone(`${F}/emisor`);
    boton(m.el, 'Cargar lo vigente')!.click();
    m.ctl.expectOne(`${F}/emisor`).flush({ ...EMISOR, nombre: 'VIGENTE FICTICIO', version: 4 });
    m.ctl.expectOne(`${F}/sucursal`).flush(...NO_EXISTE);
    await asentar(m.f);
    expect(campoPorEtiqueta(m.el, 'Nombre o razón social')!.value).toBe('VIGENTE FICTICIO');
  });

  it('la clave se busca en el catálogo vigente y se elige; Enter no envía el formulario', async () => {
    const m = await conEmisor();
    boton(m.el, 'Buscar en el catálogo: Régimen fiscal')!.click();
    await asentar(m.f);
    const texto = campoPorEtiqueta(m.el, 'Texto a buscar (Régimen fiscal)')!;
    escribir(texto, 'general');
    const tecla = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
    texto.dispatchEvent(tecla);
    expect(tecla.defaultPrevented).toBe(true);
    // La búsqueda espera la zona de la sucursal (IT-571): se responde el contexto antes del catálogo.
    m.ctl
      .expectOne((r) => r.url.endsWith('/core/sesiones/contexto'))
      .flush({
        empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
        sucursal: {
          id: 's-1',
          codigo: 'CEN',
          nombre: 'Centro',
          zonaHoraria: 'America/Mexico_City',
        },
      });
    await asentar(m.f);
    const p = m.ctl.expectOne((r) => r.url === `${F}/catalogos/c_RegimenFiscal`);
    expect(p.request.params.get('q')).toBe('general');
    expect(p.request.params.get('vigenteEn')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    p.flush(pagina([{ catalogo: 'c_RegimenFiscal', clave: 'R-9', descripcion: 'Ficticio' }]));
    await asentar(m.f);
    boton(m.el, 'Elegir R-9')!.click();
    await asentar(m.f);
    expect(campoPorEtiqueta(m.el, 'Régimen fiscal')!.value).toBe('R-9');
  });

  it('certificado: avisa el vencido, sube una vez y no deja la contraseña en ningún lado (CP-FIS-75)', async () => {
    const guardar = vi.spyOn(Storage.prototype, 'setItem');
    const registros = (['log', 'info', 'warn', 'error', 'debug'] as const).map((n) =>
      vi.spyOn(console, n),
    );
    const m = await conEmisor(EMISOR);
    await irA(m, 'Certificados');
    m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [CERTIFICADO] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-vigencia]')?.textContent).toContain('está vencido');
    boton(m.el, 'Cargar certificado')!.click();
    await asentar(m.f);
    await enviar(m.f, capa());
    expect(capa().textContent).toContain('Elige el archivo .cer.');
    m.ctl.expectNone(`${F}/emisor/certificados`);

    expect(campoPorEtiqueta(capa(), 'Contraseña de la llave')!.getAttribute('autocomplete')).toBe(
      'new-password',
    );

    elegirArchivo(capa().querySelector('[data-cer]')!, new File(['c'], 'prueba.cer'));
    elegirArchivo(capa().querySelector('[data-key]')!, new File(['k'], 'prueba.key'));
    escribir(campoPorEtiqueta(capa(), 'Contraseña de la llave'), 'secreto-ficticio');
    capa().querySelector<HTMLInputElement>('[data-es-de-sello]')!.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
    await enviar(m.f, capa());
    const primera = m.ctl.expectOne(`${F}/emisor/certificados`);
    const clave = primera.request.headers.get('Idempotency-Key');
    primera.error(new ProgressEvent('error'));
    await asentar(m.f);
    // Respuesta perdida: el mismo envío sale con la misma clave.
    await enviar(m.f, capa());
    const segunda = m.ctl.expectOne(`${F}/emisor/certificados`);
    expect(segunda.request.headers.get('Idempotency-Key')).toBe(clave);
    segunda.flush(
      { codigo: 'fis.certificado.contrasena_incorrecta', mensaje: 'x' },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(capa().textContent).toContain('La llave no abre con esa contraseña');
    expect(campoPorEtiqueta(capa(), 'Contraseña de la llave')!.value).toBe('');
    expect(JSON.stringify(guardar.mock.calls)).not.toContain('secreto-ficticio');
    for (const r of registros)
      expect(JSON.stringify(r.mock.calls)).not.toContain('secreto-ficticio');
    expect(location.href).not.toContain('secreto');
    vi.restoreAllMocks();
  });

  it('certificado: con 201 cierra el panel, avisa y vuelve a leer la lista y la preparación', async () => {
    const m = await conEmisor(EMISOR);
    const avisar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    await irA(m, 'Certificados');
    m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [] });
    await asentar(m.f);
    boton(m.el, 'Cargar certificado')!.click();
    await asentar(m.f);
    elegirArchivo(capa().querySelector('[data-cer]')!, new File(['c'], 'prueba.cer'));
    elegirArchivo(capa().querySelector('[data-key]')!, new File(['k'], 'prueba.key'));
    escribir(campoPorEtiqueta(capa(), 'Contraseña de la llave'), 'secreto-ficticio');
    capa().querySelector<HTMLInputElement>('[data-es-de-sello]')!.click();
    await asentar(m.f);
    await enviar(m.f, capa());
    const p = m.ctl.expectOne(`${F}/emisor/certificados`);
    expect(p.request.method).toBe('POST');
    const cuerpo = p.request.body as FormData;
    expect(cuerpo.get('contrasena')).toBe('secreto-ficticio');
    expect(cuerpo.get('esDeSello')).toBe('true');
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    p.flush(CERTIFICADO, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(capa().querySelector('app-certificado-formulario')).toBeNull();
    expect(avisar).toHaveBeenCalledWith('Certificado cargado');
    m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [CERTIFICADO] });
    m.ctl.expectOne(`${F}/preparacion`).flush(PREPARACION);
    await asentar(m.f);
    expect(m.el.textContent).toContain('00000000000000000001');
  });

  it('retirar con versión vieja: ofrece recargar, no reenvía y al cancelar relee la lista', async () => {
    const m = await conEmisor(EMISOR);
    const avisar = vi.spyOn(TestBed.inject(NotificacionServicio), 'mostrar');
    await irA(m, 'Certificados');
    m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [CERTIFICADO] });
    await asentar(m.f);
    for (const salida of ['Cerrar y recargar', 'Cancelar']) {
      boton(m.el, 'Retirar 00000000000000000001')!.click();
      await asentar(m.f);
      await enviar(m.f, capa());
      m.ctl
        .expectOne(`${F}/emisor/certificados/c-1/retirar`)
        .flush({ codigo: 'core.version_obsoleta', mensaje: 'x' }, { status: 409, statusText: 'x' });
      await asentar(m.f);
      await enviar(m.f, capa());
      m.ctl.expectNone(`${F}/emisor/certificados/c-1/retirar`);
      boton(capa(), salida)!.click();
      await asentar(m.f);
      m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [CERTIFICADO] });
      m.ctl.expectOne(`${F}/preparacion`).flush(PREPARACION);
      await asentar(m.f);
    }
    expect(avisar).not.toHaveBeenCalled();
  });

  it('retirar un certificado pide confirmación y manda la versión', async () => {
    const m = await conEmisor(EMISOR);
    await irA(m, 'Certificados');
    m.ctl.expectOne(`${F}/emisor/certificados`).flush({ datos: [CERTIFICADO] });
    await asentar(m.f);
    boton(m.el, 'Retirar 00000000000000000001')!.click();
    await asentar(m.f);
    m.ctl.expectNone(`${F}/emisor/certificados/c-1/retirar`);
    await enviar(m.f, capa());
    expect(m.ctl.expectOne(`${F}/emisor/certificados/c-1/retirar`).request.body).toEqual({
      version: 1,
    });
  });

  it('claves: lista las que ya no valen y las sin validar; corrige con su versión', async () => {
    const m = await conEmisor(EMISOR);
    await irA(m, 'Claves');
    const clave = {
      alcance: 'categoria',
      categoriaId: 'cat-1',
      claveProducto: 'P-1',
      validadaEn: null,
      version: 2,
    };
    m.ctl.expectOne(`${F}/claves-concepto`).flush({ datos: [clave] });
    m.ctl.expectOne(`${F}/claves-concepto/faltantes`).flush({
      faltantes: [
        {
          alcance: 'categoria',
          categoriaId: 'cat-1',
          campo: 'claveProducto',
          clave: 'P-1',
          motivo: 'vencida',
        },
      ],
    });
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/categorias?pagina=1&tamano=200`)
      .flush(pagina([{ id: 'cat-1', clave: 'FRE', nombre: 'Frenos', activo: true, version: 1 }]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-faltantes]')).toBeTruthy();
    expect(m.el.textContent).toContain('Categoría FRE Frenos: clave de producto P-1');
    expect(m.el.textContent).toContain('Sin validar');
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Editar clave de Categoría FRE Frenos')!.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Clave de producto o servicio'), 'P-2');
    await enviar(m.f, capa());
    const p = m.ctl.expectOne(`${F}/claves-concepto`);
    expect(p.request.body).toEqual({
      alcance: 'categoria',
      categoriaId: 'cat-1',
      claveProducto: 'P-2',
      claveUnidad: null,
      objetoImpuesto: null,
      version: 2,
    });
  });

  it('claves: al pasar de algo con clave a algo sin ella no quedan ni se guardan las anteriores', async () => {
    const m = await conEmisor(EMISOR);
    await irA(m, 'Claves');
    m.ctl.expectOne(`${F}/claves-concepto`).flush({
      datos: [
        {
          alcance: 'categoria',
          categoriaId: 'cat-1',
          claveProducto: 'P-1',
          claveUnidad: 'U-1',
          objetoImpuesto: 'O-1',
          validadaEn: null,
          version: 2,
        },
      ],
    });
    m.ctl.expectOne(`${F}/claves-concepto/faltantes`).flush({ faltantes: [] });
    await asentar(m.f);
    const categorias = pagina([
      { id: 'cat-1', clave: 'FRE', nombre: 'Frenos', activo: true, version: 1 },
      { id: 'cat-2', clave: 'MOT', nombre: 'Motor', activo: true, version: 1 },
    ]);
    m.ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200`).flush(categorias);
    await asentar(m.f);
    boton(m.el, 'Asignar clave')!.click();
    await asentar(m.f);
    m.ctl.expectOne(`${API}/cat/categorias?pagina=1&tamano=200&activo=true`).flush(categorias);
    await asentar(m.f);
    const elegir = (nombre: string) =>
      elegirOpcion(() => asentar(m.f), capa(), 'Categoría', nombre);
    const valores = () =>
      [
        'Clave de producto o servicio',
        'Clave de unidad (opcional)',
        'Objeto de impuesto (opcional)',
      ].map((e) => campoPorEtiqueta(capa(), e)!.value);
    await elegir('FRE Frenos');
    expect(valores()).toEqual(['P-1', 'U-1', 'O-1']);
    await elegir('MOT Motor');
    expect(valores()).toEqual(['', '', '']);
    await enviar(m.f, capa());
    m.ctl.expectNone(`${F}/claves-concepto`);
    await elegir('FRE Frenos');
    boton(capa(), 'Concepto')!.click();
    await asentar(m.f);
    expect(valores()).toEqual(['', '', '']);
  });

  it('impuestos: la tasa se copia del catálogo; la cuota rechaza la coma y va como número', async () => {
    const m = await conEmisor(EMISOR);
    await irA(m, 'Impuestos');
    m.ctl.expectOne(`${F}/impuestos`).flush({ datos: [] });
    m.ctl
      .expectOne(`${API}/cat/impuestos?pagina=1&tamano=200&activo=true`)
      .flush(pagina([{ id: 'i-1', clave: 'IMP', nombre: 'Ficticio', tasa: 7.5, activo: true }]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Sin correspondencia');
    boton(m.el, 'Capturar IMP')!.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Impuesto del SAT'), 'I-1');
    escribir(campoPorEtiqueta(capa(), 'Tipo de factor'), 'Factor');
    escribir(campoPorEtiqueta(capa(), 'Tasa o cuota'), '0,075');
    await enviar(m.f, capa());
    expect(capa().textContent).toContain('con punto decimal');
    m.ctl.expectNone(`${F}/impuestos`);
    escribir(campoPorEtiqueta(capa(), 'Tasa o cuota'), '0.075000');
    expect(await violacionesAxe(capa())).toEqual([]);
    await enviar(m.f, capa());
    expect(m.ctl.expectOne(`${F}/impuestos`).request.body).toEqual({
      impuestoClave: 'IMP',
      tasa: 7.5,
      impuestoSat: 'I-1',
      tipoFactor: 'Factor',
      tasaOCuota: 0.075,
    });
  });

  it('formas de pago: sin acceso a las del negocio lo avisa y no inventa ninguna', async () => {
    const m = await conEmisor(EMISOR);
    await irA(m, 'Formas de pago');
    m.ctl.expectOne(`${F}/formas-pago`).flush({ datos: [] });
    m.ctl
      .expectOne((r) => r.url === `${API}/core/catalogos/formas-pago`)
      .flush({}, { status: 403, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-origen]')).toBeTruthy();
    boton(m.el, 'Capturar Saldo a favor')!.click();
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'Forma de pago del SAT'), 'F-1');
    await enviar(m.f, capa());
    expect(m.ctl.expectOne(`${F}/formas-pago`).request.body).toEqual({
      origen: 'saldoFavor',
      formaClave: '',
      claveSat: 'F-1',
    });
  });

  it('datos fiscales del receptor: alta con cuerpo exacto y error del servidor en su campo; pasa axe', async () => {
    const m = await conEmisor(EMISOR);
    TestBed.inject(SuperposicionServicio).abrirPanel(FormularioDeReceptor, {
      titulo: 'Datos fiscales',
      datos: { terceroId: 't-1', cliente: 'Cliente ficticio' },
    });
    await asentar(m.f);
    m.ctl.expectOne(`${F}/receptores/t-1`).flush(...NO_EXISTE);
    await asentar(m.f);
    escribir(campoPorEtiqueta(capa(), 'RFC'), 'bbb010101bb1');
    const panel = capa().querySelector('app-receptor-formulario')!;
    escribir(campoPorEtiqueta(capa(), 'Nombre o razón social'), 'CLIENTE FICTICIO');
    escribir(campoPorEtiqueta(panel, 'Régimen fiscal'), 'R-1');
    escribir(campoPorEtiqueta(panel, 'Código postal fiscal'), '00000');
    expect(await violacionesAxe(capa())).toEqual([]);
    await enviar(m.f, panel);
    const p = m.ctl.expectOne(`${F}/receptores/t-1`);
    expect(p.request.body).toEqual({
      rfc: 'BBB010101BB1',
      nombre: 'CLIENTE FICTICIO',
      regimenFiscal: 'R-1',
      codigoPostal: '00000',
      usoHabitual: null,
      correo: null,
    });
    p.flush(
      {
        codigo: 'core.datos_invalidos',
        mensaje: 'x',
        detalle: [{ campo: 'codigoPostal', mensaje: 'No está vigente en el catálogo.' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(panel.textContent).toContain('No está vigente en el catálogo.');
    expect(location.href).not.toContain('BBB010101BB1');
  });
});

describe('Vigencia del certificado (IT-068; SPEC-FIS-001 §6.1 punto 14)', () => {
  it('T5: el parámetro sustituye a los 60 días; sin él quedan 60', () => {
    const ahora = Date.parse('2026-12-01T00:00:00Z');
    const en45 = '2027-01-15T00:00:00Z';
    expect(estadoDeVigencia(en45, ahora).aviso).toBe(60);
    expect(estadoDeVigencia(en45, ahora, 30).estado).toBe('vigente');
    expect(estadoDeVigencia(en45, ahora, 90).aviso).toBe(90);
  });

  it('la vigencia distingue vencido, por vencer y vigente', () => {
    const ahora = Date.parse('2026-12-03T00:00:00Z');
    expect(estadoDeVigencia('2026-12-02T00:00:00Z', ahora).estado).toBe('vencido');
    expect(estadoDeVigencia('2027-02-01T00:00:00Z', ahora).estado).toBe('por-vencer');
    expect(estadoDeVigencia('2027-02-03T00:00:00Z', ahora).estado).toBe('vigente');
  });

  it('IT-073: avisa a 60, 30, 15 y 7 días, y a una semana pasa a peligro', () => {
    const ahora = Date.parse('2026-12-03T00:00:00Z');
    const en = (dias: number) =>
      estadoDeVigencia(new Date(ahora + dias * 86_400_000).toISOString(), ahora);
    expect(en(61).estado).toBe('vigente');
    expect([60, 31, 30, 16, 15, 8, 7, 1].map((d) => en(d).aviso)).toEqual([
      60, 60, 30, 30, 15, 15, 7, 7,
    ]);
    expect(tonoDeVigencia(en(8))).toBe('advertencia');
    expect(tonoDeVigencia(en(7))).toBe('peligro');
    expect(tonoDeVigencia(en(-1))).toBe('peligro');
  });
});
