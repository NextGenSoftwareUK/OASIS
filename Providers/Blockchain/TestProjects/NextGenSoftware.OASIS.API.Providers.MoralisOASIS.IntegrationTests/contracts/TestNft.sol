// SPDX-License-Identifier: MIT
pragma solidity ^0.8.20;

/// Minimal ERC-721 subset (ownerOf, safeTransferFrom to EOAs, ERC721Burnable-style burn) used only on a disposable anvil node.
contract TestNft {
    mapping(uint256 => address) private _owners;
    event Transfer(address indexed from, address indexed to, uint256 indexed tokenId);

    function mint(address to, uint256 tokenId) external {
        require(_owners[tokenId] == address(0), "exists");
        _owners[tokenId] = to;
        emit Transfer(address(0), to, tokenId);
    }

    function ownerOf(uint256 tokenId) external view returns (address) {
        address owner = _owners[tokenId];
        require(owner != address(0), "nonexistent");
        return owner;
    }

    function safeTransferFrom(address from, address to, uint256 tokenId) external {
        require(_owners[tokenId] == from && from == msg.sender, "not owner");
        require(to != address(0) && to.code.length == 0, "bad receiver");
        _owners[tokenId] = to;
        emit Transfer(from, to, tokenId);
    }

    function burn(uint256 tokenId) external {
        require(_owners[tokenId] == msg.sender, "not owner");
        delete _owners[tokenId];
        emit Transfer(msg.sender, address(0), tokenId);
    }
}
