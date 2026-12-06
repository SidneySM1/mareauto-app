// Confirmação de ação destrutiva (ex.: cancelar convite): ícone, título, texto e Cancelar/confirmar.
import type { ComponentProps, ReactNode } from "react";
import { Heading as AriaHeading } from "react-aria-components";
import { Dialog, Modal, ModalOverlay } from "@/components/application/modals/modal";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";

interface ConfirmModalProps {
    isOpen: boolean;
    icon: ComponentProps<typeof FeaturedIcon>["icon"];
    title: string;
    children: ReactNode;
    confirmLabel: string;
    busy: boolean;
    onConfirm: () => void;
    onClose: () => void;
}

export function ConfirmModal({ isOpen, icon, title, children, confirmLabel, busy, onConfirm, onClose }: ConfirmModalProps) {
    return (
        <ModalOverlay isOpen={isOpen} isDismissable={!busy} onOpenChange={(open) => !open && onClose()}>
            <Modal>
                <Dialog>
                    <div className="w-full max-w-[400px] overflow-hidden rounded-2xl bg-primary shadow-xl">
                        <div className="flex flex-col gap-4 px-4 pt-5 sm:px-6 sm:pt-6">
                            <FeaturedIcon icon={icon} theme="light" color="error" size="md" />
                            <div className="flex flex-col gap-1">
                                <AriaHeading slot="title" className="text-md font-semibold text-primary">
                                    {title}
                                </AriaHeading>
                                <p className="text-sm text-tertiary">{children}</p>
                            </div>
                        </div>
                        <div className="mt-6 grid grid-cols-2 gap-3 border-t border-secondary p-4 sm:px-6">
                            <Button color="secondary" size="lg" isDisabled={busy} onClick={onClose}>
                                Voltar
                            </Button>
                            <Button color="primary-destructive" size="lg" isLoading={busy} showTextWhileLoading onClick={onConfirm}>
                                {confirmLabel}
                            </Button>
                        </div>
                    </div>
                </Dialog>
            </Modal>
        </ModalOverlay>
    );
}
