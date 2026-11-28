#!/usr/bin/env bash
set -euo pipefail

pacman-key --init
pacman-key --populate archlinux

sed -i '1i Server = https://mirrors.tuna.tsinghua.edu.cn/archlinux/$repo/os/$arch' /etc/pacman.d/mirrorlist

printf '\n[archlinuxcn]\nServer = https://mirrors.tuna.tsinghua.edu.cn/archlinuxcn/$arch\n' >> /etc/pacman.conf

pacman -Syy --noconfirm
pacman -S --noconfirm archlinuxcn-keyring
pacman -Syy --noconfirm

# runtime dependencies (kept)
pacman -S --noconfirm aspnet-runtime lame

# build-only dependencies (removed after build)
pacman -S --noconfirm base-devel git sudo yay

useradd -m builder
echo 'builder ALL=(ALL) NOPASSWD: ALL' >> /etc/sudoers

runuser -u builder -- env HOME=/home/builder yay -S --noconfirm --removemake --cleanafter vgmstream-git

# remove remaining build-only packages (cascade removes their unneeded deps)
pacman -Rns --noconfirm yay base-devel git sudo

# sweep any remaining orphans
for _ in 1 2 3; do
    orphans="$(pacman -Qtdq || true)"
    [ -n "$orphans" ] || break
    pacman -Rns --noconfirm $orphans || true
done

# clear package cache and leftover files
rm -rf /var/cache/pacman/pkg/* /home/builder/.cache /home/builder/.config /home/builder/.local

userdel -r builder
rm -f /setup.sh
