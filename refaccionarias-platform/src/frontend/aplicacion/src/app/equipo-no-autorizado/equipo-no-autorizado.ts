import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  viewChild,
} from '@angular/core';
import { EquipoServicio, type MotivoEquipoBloqueado } from '@nucleo/dispositivo/equipo.servicio';
import {
  MENSAJE_EQUIPO_NO_RECONOCIDO,
  MENSAJE_EQUIPO_PC_SIN_IDENTIDAD,
  MENSAJE_EQUIPO_REVOCADO,
  MENSAJE_EQUIPO_SUSPENDIDO,
} from '@nucleo/dispositivo/syn.mensajes';
import { Aviso, type TonoAviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';

/** Texto y tono de cada motivo (propuesta única, «Mensajes de pantalla»). */
export const AVISO_DE_MOTIVO: Readonly<
  Record<MotivoEquipoBloqueado, { readonly texto: string; readonly tono: TonoAviso }>
> = {
  suspendida: { texto: MENSAJE_EQUIPO_SUSPENDIDO, tono: 'advertencia' },
  revocada: { texto: MENSAJE_EQUIPO_REVOCADO, tono: 'peligro' },
  'no-reconocida': { texto: MENSAJE_EQUIPO_NO_RECONOCIDO, tono: 'peligro' },
};

/**
 * Equipo no autorizado (IT-850; enmienda de SPEC-SYN-001 §6.2). El servidor no deja entrar a este equipo: suspendido,
 * revocado o con un certificado que no conoce. Explica qué hacer y ofrece «Volver a comprobar». No pide código ni
 * contraseña: en una PC el código se usa en el guion «Autorizar equipo», no en la página. En modo `compacto` solo
 * muestra el aviso de «PC sin identidad», encima de «Activar esta computadora». Se carga con `@defer`: sus textos no
 * entran al paquete inicial.
 */
@Component({
  selector: 'app-equipo-no-autorizado',
  imports: [Aviso, Boton],
  templateUrl: './equipo-no-autorizado.html',
  styleUrl: './equipo-no-autorizado.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EquipoNoAutorizado implements AfterViewInit {
  protected readonly equipo = inject(EquipoServicio);
  /** Motivo a explicar; sin motivo (modo compacto) se muestra «PC sin identidad». */
  readonly motivo = input<MotivoEquipoBloqueado | null>(null);
  readonly compacto = input(false);

  protected readonly sinIdentidad = MENSAJE_EQUIPO_PC_SIN_IDENTIDAD;
  protected readonly aviso = computed(() => {
    const m = this.motivo();
    return m ? AVISO_DE_MOTIVO[m] : null;
  });
  private readonly titulo = viewChild<ElementRef<HTMLElement>>('titulo');

  ngAfterViewInit(): void {
    // El foco entra al título: lo primero que lee un lector de pantalla es qué pasó.
    this.titulo()?.nativeElement.focus();
  }

  protected volverAComprobar(): void {
    void this.equipo.consultar();
  }
}
