import type { ReactNode } from "react";
import type { SwitchFieldProps as AriaSwitchFieldProps } from "react-aria-components";
import { SwitchButton as AriaSwitchButton, SwitchField as AriaSwitchField } from "react-aria-components";
import { cx } from "@/utils/cx";

interface ToggleBaseProps {
    size?: "sm" | "md";
    slim?: boolean;
    className?: string;
    isHovered?: boolean;
    isFocusVisible?: boolean;
    isSelected?: boolean;
    isDisabled?: boolean;
}

export const ToggleBase = ({ className, isHovered, isDisabled, isFocusVisible, isSelected, slim, size = "sm" }: ToggleBaseProps) => {
    const styles = {
        default: {
            sm: {
                root: "h-5 w-9 p-0.5",
                switch: cx("size-4", isSelected && "translate-x-4"),
            },
            md: {
                root: "h-6 w-11 p-0.5",
                switch: cx("size-5", isSelected && "translate-x-5"),
            },
        },
        slim: {
            sm: {
                root: "h-4 w-8",
                switch: cx("size-4", isSelected && "translate-x-4"),
            },
            md: {
                root: "h-5 w-10",
                switch: cx("size-5", isSelected && "translate-x-5"),
            },
        },
    };

    const classes = slim ? styles.slim[size] : styles.default[size];

    return (
        <div
            className={cx(
                "cursor-pointer rounded-full bg-tertiary ring-[0.5px] ring-secondary outline-focus-ring transition duration-150 ease-linear ring-inset",
                // brand-600 fixo (nao bg-brand-solid): no NeoHub e igual (solid=600),
                // e no Assinko fica o verde 600 em vez do lima claro do botao.
                isSelected && "bg-brand-600",
                isSelected && isHovered && "bg-brand-700",
                isDisabled && "cursor-not-allowed opacity-50",
                isFocusVisible && "outline-2 outline-offset-2",

                slim && "ring-1",
                slim && isSelected && "ring-transparent",
                classes.root,
                className,
            )}
        >
            <div
                style={{
                    transition: "transform 0.15s ease-in-out, translate 0.15s ease-in-out, border-color 0.1s linear, background-color 0.1s linear",
                }}
                className={cx(
                    "rounded-full bg-fg-white shadow-sm",

                    slim && "shadow-xs",
                    slim && "border border-toggle-border",
                    slim && isSelected && "border-toggle-slim-border_pressed",
                    slim && isSelected && isHovered && "border-toggle-slim-border_pressed-hover",

                    classes.switch,
                )}
            />
        </div>
    );
};

const styles = {
    sm: {
        root: "gap-2",
        textWrapper: "",
        label: "text-sm font-medium",
        hint: "text-sm",
    },
    md: {
        root: "gap-3",
        textWrapper: "gap-0.5",
        label: "text-md font-medium",
        hint: "text-md",
    },
};

interface ToggleProps extends AriaSwitchFieldProps {
    size?: "sm" | "md";
    label?: string;
    hint?: ReactNode;
    /** Switch antes do texto (à esquerda) */
    switchFirst?: boolean;
    slim?: boolean;
}

export const Toggle = ({ label, hint, className, size = "sm", slim, switchFirst, ...ariaSwitchProps }: ToggleProps) => {
    return (
        // Switch do react-aria está deprecado: SwitchField é o campo, SwitchButton o rótulo clicável com o switch
        <AriaSwitchField {...ariaSwitchProps} className={(state) => cx("w-max max-w-full", typeof className === "function" ? className(state) : className)}>
            <AriaSwitchButton className={(state) => cx("flex w-max max-w-full items-start", switchFirst && "flex-row-reverse justify-end", state.isDisabled && "cursor-not-allowed", styles[size].root)}>
                {({ isSelected, isDisabled, isFocusVisible, isHovered }) => (
                    <>
                        {(label || hint) && (
                            <div className={cx("flex min-w-0 flex-col", styles[size].textWrapper)}>
                                {label && <p className={cx("text-secondary select-none", styles[size].label)}>{label}</p>}
                                {hint && (
                                    <span className={cx("text-tertiary", styles[size].hint)} onClick={(event) => event.stopPropagation()}>
                                        {hint}
                                    </span>
                                )}
                            </div>
                        )}
                        <ToggleBase
                            slim={slim}
                            size={size}
                            isHovered={isHovered}
                            isDisabled={isDisabled}
                            isFocusVisible={isFocusVisible}
                            isSelected={isSelected}
                            className={cx("shrink-0", slim && "mt-0.5")}
                        />
                    </>
                )}
            </AriaSwitchButton>
        </AriaSwitchField>
    );
};
