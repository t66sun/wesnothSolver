#pragma once
#include "wire.hpp"
#include <filesystem>
#include <fstream>
#include <iomanip>
#include <numeric>

namespace wsnn {
inline constexpr char format[] = "wesnoth.mlp.v1";
struct Neuron {
    Features weights{};
    float bias = 0, output = 0;
    float activate(const Features& x) const {
        return std::tanh(std::inner_product(weights.begin(),weights.end(),x.begin(),bias));
    }
};

struct Mlp final : Scorer {
    std::vector<Neuron> hidden;
    float score(const Features& x) const override {
        float sum = 0;
        for (const auto& neuron : hidden) sum += neuron.output * neuron.activate(x);
        return sum;
    }
};

inline float parameter(double v) {
    require(std::isfinite(v) && std::abs(v) <= 1000, "Invalid network parameter");
    return static_cast<float>(v);
}

inline Mlp load(const std::filesystem::path& path) {
    std::ifstream file(path,std::ios::binary | std::ios::ate);
    require(file.good() && file.tellg() > 0 && file.tellg() <= 1024*1024, "Missing or oversized model");
    std::string bytes(static_cast<size_t>(file.tellg()),'\0');
    file.seekg(0);
    file.read(bytes.data(),static_cast<std::streamsize>(bytes.size()));
    require(file.good(), "Truncated model");
    const auto data = parse(bytes);
    require(data.GetNamedString(L"format") == winrt::to_hstring(format), "Unsupported model format");
    require(data.GetNamedString(L"schema") == winrt::to_hstring(schema), "Feature schema mismatch");
    auto keys = data.GetNamedArray(L"inputs");
    require(keys.Size() == names.size(), "Input count mismatch");
    for (uint32_t i=0; i<keys.Size(); ++i)
        require(keys.GetStringAt(i) == winrt::to_hstring(names[i]), "Input order mismatch");
    auto weights = data.GetNamedArray(L"weights");
    auto bias = data.GetNamedArray(L"bias");
    auto output = data.GetNamedArray(L"output");
    auto width = weights.Size();
    require(width >= 1 && width <= 128 && width == bias.Size() && width == output.Size(),
            "Hidden layer shape mismatch");
    Mlp model;
    for (uint32_t h=0; h<width; ++h) {
        auto row = weights.GetArrayAt(h);
        require(row.Size() == names.size(), "Weight row shape mismatch");
        Neuron neuron;
        for (uint32_t i=0; i<row.Size(); ++i) neuron.weights[i] = parameter(row.GetNumberAt(i));
        neuron.bias = parameter(bias.GetNumberAt(h));
        neuron.output = parameter(output.GetNumberAt(h));
        model.hidden.push_back(neuron);
    }
    return model;
}
} // namespace wsnn
