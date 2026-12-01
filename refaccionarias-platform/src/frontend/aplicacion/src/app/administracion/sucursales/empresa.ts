import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { Empresa as EmpresaDto } from '@nucleo/administracion';
import { Organizacion } from '@nucleo/administracion';
import { AdministracionServicio, ErrorUi } from '@nucleo/administracion';
import { Aviso, Boton, Campo, NotificacionServicio } from '@ui';

/**
 * Empresa propia y organización (IT-016, alcance 4). La empresa se consulta y se edita con su
 * versión; la organización solo se consulta (catalogo-api §2). Empresa y organización salen de la
 * sesión del servidor: aquí no se elige ninguna.
 */
@Component({
  selector: 'app-empresa',
  imports: [Aviso, Boton, Campo],
  templateUrl: './empresa.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Empresa implements OnInit {
  private readonly api = inject(AdministracionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly empresa = signal<EmpresaDto | null>(null);
  protected readonly organizacion = signal<Organizacion | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);

  protected readonly razonSocial = signal('');
  protected readonly identificadorFiscal = signal('');
  protected readonly moneda = signal('');
  protected readonly zonaHoraria = signal('');
  protected readonly preciosConImpuesto = signal(false);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});

  protected readonly cambiada = computed(() => {
    const e = this.empresa();
    return (
      e !== null &&
      (this.razonSocial() !== e.razonSocial ||
        this.identificadorFiscal() !== e.identificadorFiscal ||
        this.moneda() !== e.moneda ||
        this.zonaHoraria() !== e.zonaHoraria ||
        this.preciosConImpuesto() !== e.preciosConImpuesto)
    );
  });

  async ngOnInit(): Promise<void> {
    await this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const [empresa, organizacion] = await Promise.all([
      this.api.obtenerEmpresaPropia(),
      this.api.obtenerOrganizacion(),
    ]);
    this.cargando.set(false);
    if (organizacion.ok) this.organizacion.set(organizacion.valor);
    if (!empresa.ok) {
      this.error.set(empresa.error);
      return;
    }
    if (empresa.valor) this.aplicar(empresa.valor);
    if (!organizacion.ok) this.error.set(organizacion.error);
  }

  private aplicar(e: EmpresaDto): void {
    this.empresa.set(e);
    this.razonSocial.set(e.razonSocial);
    this.identificadorFiscal.set(e.identificadorFiscal);
    this.moneda.set(e.moneda);
    this.zonaHoraria.set(e.zonaHoraria);
    this.preciosConImpuesto.set(e.preciosConImpuesto);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    const e = this.empresa();
    if (this.ocupado() || !e) return;
    const faltan: Record<string, string> = {};
    if (!this.razonSocial().trim()) faltan['razonSocial'] = 'Escribe la razón social.';
    if (!this.identificadorFiscal().trim())
      faltan['identificadorFiscal'] = 'Escribe el identificador fiscal.';
    if (!this.moneda().trim()) faltan['moneda'] = 'Escribe la moneda.';
    if (!this.zonaHoraria().trim()) faltan['zonaHoraria'] = 'Escribe la zona horaria.';
    this.errores.set(faltan);
    if (Object.keys(faltan).length) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.editarEmpresa(
      e.id,
      {
        razonSocial: this.razonSocial().trim(),
        identificadorFiscal: this.identificadorFiscal().trim(),
        moneda: this.moneda().trim(),
        zonaHoraria: this.zonaHoraria().trim(),
        preciosConImpuesto: this.preciosConImpuesto(),
      },
      e.version,
    );
    this.ocupado.set(false);
    if (r.ok) {
      this.aplicar(r.valor);
      this.notificaciones.mostrar('Empresa guardada');
    } else {
      this.error.set(r.error);
    }
  }
}
