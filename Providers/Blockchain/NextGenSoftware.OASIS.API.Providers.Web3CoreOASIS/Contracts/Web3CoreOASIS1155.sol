// SPDX-License-Identifier: MIT
pragma solidity ^0.8.20;

import "./@openzeppelin/contracts/token/ERC1155/ERC1155.sol";
import "./@openzeppelin/contracts/access/Ownable.sol";
import "./@openzeppelin/contracts/utils/Base64.sol";

/// Explicit OASIS ERC-1155 collection using the maintained mint(address,string) extension.
contract Web3CoreOASIS1155 is ERC1155, Ownable {
    uint256 private nextTokenId;
    mapping(uint256 => string) public nftMetadata;

    constructor() ERC1155("") Ownable(msg.sender) {}

    function mint(address to, string memory metadataJson) external onlyOwner {
        uint256 tokenId = nextTokenId++;
        nftMetadata[tokenId] = metadataJson;
        _mint(to, tokenId, 1, "");
    }

    function uri(uint256 tokenId) public view override returns (string memory) {
        return string.concat("data:application/json;base64,", Base64.encode(bytes(nftMetadata[tokenId])));
    }
}
